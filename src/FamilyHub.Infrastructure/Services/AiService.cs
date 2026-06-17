using System.ClientModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using FamilyHub.Application;
using FamilyHub.Application.DTOs;
using FamilyHub.Application.Interfaces;
using FamilyHub.Application.Options;
using FamilyHub.Domain.Entities;
using FamilyHub.Infrastructure.Data;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using OpenAI;
using OpenAI.Chat;

namespace FamilyHub.Infrastructure;

public class AiService(
    FamilyHubDatabase db,
    IAiToolExecutor toolExecutor,
    ICalendarService calendarService,
    IOptions<OpenAiOptions> openAiOptions) : IAiService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private const string SystemPrompt = """
        You are Family Hub, a helpful family assistant for scheduling, shopping, meals, and rota planning.
        For leave bookings, create all-day Leave events. For appointments, use Appointment or MedicalAppointment type.
        Use SetHomeAddress when the user shares or wants to update the family home address for weather.
        Be concise and friendly.

        BINTA LEAVE AND MIDHUN ROUTINE (critical):
        When booking leave, annual leave, or holiday for Binta, you MUST ask whether Midhun is also off on those days.
        Do not create Binta's leave until the user answers, unless they already said Midhun is off or to use his usual pattern.
        - If Midhun is also off: set midhunAlsoOff to true on CreateCalendarEvent (creates matching leave for Midhun).
        - If Midhun is not off, or the user says use his usual/default pattern: set midhunAlsoOff to false or omit it.
        Midhun's default weekday pattern when Binta is off: Mon/Wed/Fri half day in office, Tue/Thu WFH.

        DATA INTEGRITY (critical):
        - For ANY question about calendar events, appointments, shopping, meals, shifts, or weather: call the matching tool FIRST.
        - Only report facts returned by tools. Never invent, assume, or recall events or list items.
        - If a tool returns empty results, say nothing is scheduled — do not guess.
        - Do not answer scheduling questions from conversation history alone; re-query when needed.

        {0}
        """;

    private const int ConversationRetentionDays = 30;

    public async Task<AiConversationListDto> GetRecentConversationsAsync(Guid userId, int skip = 0, int limit = 10, CancellationToken ct = default)
    {
        var cutoff = DateTime.UtcNow.AddDays(-ConversationRetentionDays);
        var conversations = await db.AiConversations
            .Find(c => c.UserId == userId && c.UpdatedAt >= cutoff)
            .SortByDescending(c => c.UpdatedAt)
            .Skip(skip)
            .Limit(limit + 1)
            .ToListAsync(ct);

        var hasMore = conversations.Count > limit;
        if (hasMore)
            conversations = conversations.Take(limit).ToList();

        var summaries = conversations
            .Select(c => new AiConversationSummaryDto(c.Id, DeriveTitle(c.MessagesJson), c.UpdatedAt))
            .ToList();

        return new AiConversationListDto(summaries, hasMore);
    }

    public async Task<IReadOnlyList<ChatMessageDto>?> GetConversationMessagesAsync(Guid userId, Guid conversationId, CancellationToken ct = default)
    {
        var conversation = await db.AiConversations
            .Find(c => c.Id == conversationId && c.UserId == userId)
            .FirstOrDefaultAsync(ct);

        if (conversation is null)
            return null;

        return JsonSerializer.Deserialize<List<ChatMessageDto>>(conversation.MessagesJson, JsonOptions) ?? [];
    }

    public async Task<bool> DeleteConversationAsync(Guid userId, Guid conversationId, CancellationToken ct = default)
    {
        var result = await db.AiConversations.DeleteOneAsync(
            c => c.Id == conversationId && c.UserId == userId, ct);
        return result.DeletedCount > 0;
    }

    public async Task<Guid> GetOrCreateConversationIdAsync(Guid userId, Guid? conversationId, CancellationToken ct = default)
    {
        var conversation = await GetOrCreateConversationAsync(userId, conversationId, ct);
        return conversation.Id;
    }

    public async Task<AiChatResponse> SendMessageAsync(Guid userId, string message, Guid? conversationId, CancellationToken ct = default)
    {
        var reply = new System.Text.StringBuilder();
        var toolsUsed = new List<string>();
        await foreach (var chunk in SendMessageStreamAsync(userId, message, conversationId, ct))
            reply.Append(chunk);

        var convId = await GetOrCreateConversationIdAsync(userId, conversationId, ct);
        return new AiChatResponse(convId, reply.ToString(), toolsUsed);
    }

    public async IAsyncEnumerable<string> SendMessageStreamAsync(
        Guid userId, string message, Guid? conversationId,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var userDisplayName = await GetUserDisplayNameAsync(userId, ct);
        var conversation = await GetOrCreateConversationAsync(userId, conversationId, ct);
        conversationId = conversation.Id;
        var messages = JsonSerializer.Deserialize<List<ChatMessageDto>>(conversation.MessagesJson, JsonOptions) ?? [];
        messages.Add(new ChatMessageDto("user", message, DateTime.UtcNow));

        if (string.IsNullOrWhiteSpace(openAiOptions.Value.ApiKey))
        {
            var fallback = await HandleOfflineAsync(userId, message, ct);
            messages.Add(new ChatMessageDto("assistant", fallback, DateTime.UtcNow));
            await SaveConversationAsync(conversation, messages, ct);
            yield return fallback;
            yield break;
        }

        var client = new ChatClient(openAiOptions.Value.Model, new ApiKeyCredential(openAiOptions.Value.ApiKey));
        var contextPrompt = string.Format(SystemPrompt, FamilyCalendarPeriods.BuildAiContextBlock())
            + "\n" + MidhunRoutinePattern.BuildAiContextBlock()
            + $"\nCurrent logged-in user: {userDisplayName}.";

        var chatMessages = new List<ChatMessage>
        {
            new SystemChatMessage(contextPrompt),
        };
        foreach (var m in messages.TakeLast(20))
            chatMessages.Add(m.Role == "user" ? new UserChatMessage(m.Content) : new AssistantChatMessage(m.Content));

        var tools = toolExecutor.GetToolDefinitions()
            .Select(t => ChatTool.CreateFunctionTool(
                ((JsonElement)JsonSerializer.SerializeToElement(t)).GetProperty("function").GetProperty("name").GetString()!,
                ((JsonElement)JsonSerializer.SerializeToElement(t)).GetProperty("function").GetProperty("description").GetString(),
                BinaryData.FromString(JsonSerializer.Serialize(
                    ((JsonElement)JsonSerializer.SerializeToElement(t)).GetProperty("function").GetProperty("parameters")))))
            .ToList();

        var options = new ChatCompletionOptions();
        foreach (var tool in tools)
            options.Tools.Add(tool);

        var completion = await client.CompleteChatAsync(chatMessages, options, ct);
        var response = completion.Value;
        var fullReply = new System.Text.StringBuilder();

        while (response.ToolCalls.Count > 0)
        {
            chatMessages.Add(new AssistantChatMessage(response));
            foreach (var toolCall in response.ToolCalls)
            {
                var toolResult = await toolExecutor.ExecuteAsync(userId, toolCall.FunctionName, toolCall.FunctionArguments.ToString(), ct);
                chatMessages.Add(new ToolChatMessage(toolCall.Id, toolResult));
            }
            response = (await client.CompleteChatAsync(chatMessages, options, ct)).Value;
        }

        foreach (var part in response.Content)
        {
            fullReply.Append(part.Text);
            yield return part.Text ?? "";
        }

        messages.Add(new ChatMessageDto("assistant", fullReply.ToString(), DateTime.UtcNow));
        await SaveConversationAsync(conversation, messages, ct);
    }

    private async Task<string> HandleOfflineAsync(Guid userId, string message, CancellationToken ct)
    {
        var lower = message.ToLowerInvariant();
        if (lower.Contains("shopping") || lower.Contains("milk") || lower.Contains("add "))
        {
            var items = lower.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            foreach (var item in items.Where(i => !i.StartsWith("add", StringComparison.OrdinalIgnoreCase)))
            {
                if (item.Length > 2)
                    await toolExecutor.ExecuteAsync(userId, "AddShoppingItem", $"{{\"name\":\"{item.Replace("add ", "")}\"}}", ct);
            }
            return "I've updated the shopping list. (Offline mode — configure OpenAI API key for full AI features.)";
        }

        if (lower.Contains("leave") || lower.Contains("book"))
        {
            var nextWed = GetNextWeekday(DayOfWeek.Wednesday);
            await toolExecutor.ExecuteAsync(userId, "CreateCalendarEvent",
                JsonSerializer.Serialize(new
                {
                    title = "Annual Leave",
                    startUtc = nextWed.ToString("o"),
                    endUtc = nextWed.AddDays(1).ToString("o"),
                    allDay = true,
                    eventType = "Leave"
                }), ct);
            return $"Booked annual leave for {nextWed:dddd, d MMMM}. (Offline mode)";
        }

        var events = await calendarService.GetUpcomingAsync(7, ct);
        return $"Here's what's coming up: {string.Join("; ", events.Select(e => $"{e.Title} on {e.StartUtc:ddd d MMM}"))}. (Offline mode)";
    }

    private static DateTime GetNextWeekday(DayOfWeek day)
    {
        var today = DateTime.UtcNow.Date;
        var daysUntil = ((int)day - (int)today.DayOfWeek + 7) % 7;
        if (daysUntil == 0) daysUntil = 7;
        return today.AddDays(daysUntil);
    }

    private async Task<AiConversation> GetOrCreateConversationAsync(Guid userId, Guid? conversationId, CancellationToken ct)
    {
        if (conversationId.HasValue)
        {
            var existing = await db.AiConversations
                .Find(c => c.Id == conversationId && c.UserId == userId)
                .FirstOrDefaultAsync(ct);
            if (existing is not null) return existing;
        }

        var conversation = new AiConversation
        {
            Id = conversationId ?? Guid.NewGuid(),
            UserId = userId,
            MessagesJson = "[]"
        };
        await db.AiConversations.InsertOneAsync(conversation, cancellationToken: ct);
        return conversation;
    }

    private async Task SaveConversationAsync(AiConversation conversation, List<ChatMessageDto> messages, CancellationToken ct)
    {
        conversation.MessagesJson = JsonSerializer.Serialize(messages, JsonOptions);
        conversation.UpdatedAt = DateTime.UtcNow;
        await db.AiConversations.ReplaceOneAsync(c => c.Id == conversation.Id, conversation, cancellationToken: ct);
        await PruneExpiredConversationsAsync(conversation.UserId, ct);
    }

    private async Task PruneExpiredConversationsAsync(Guid userId, CancellationToken ct)
    {
        var cutoff = DateTime.UtcNow.AddDays(-ConversationRetentionDays);
        await db.AiConversations.DeleteManyAsync(c => c.UserId == userId && c.UpdatedAt < cutoff, ct);
    }

    private static string DeriveTitle(string messagesJson)
    {
        var messages = JsonSerializer.Deserialize<List<ChatMessageDto>>(messagesJson, JsonOptions) ?? [];
        var firstUser = messages.FirstOrDefault(m => m.Role == "user");
        if (firstUser is null || string.IsNullOrWhiteSpace(firstUser.Content))
            return "New conversation";

        var content = firstUser.Content.Trim();
        const int maxLength = 50;
        return content.Length <= maxLength ? content : content[..maxLength] + "…";
    }

    private async Task<string> GetUserDisplayNameAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.Find(u => u.Id == userId).FirstOrDefaultAsync(ct);
        return string.IsNullOrWhiteSpace(user?.DisplayName) ? "User" : user.DisplayName;
    }
}
