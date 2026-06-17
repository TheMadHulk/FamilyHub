namespace FamilyHub.Application.DTOs;

public record ChatMessageDto(string Role, string Content, DateTime Timestamp);

public record AiChatRequest(string Message, Guid? ConversationId);

public record AiChatResponse(
    Guid ConversationId,
    string Reply,
    IReadOnlyList<string> ToolsUsed);

public record AiConversationSummaryDto(Guid Id, string Title, DateTime UpdatedAt);

public record AiConversationListDto(IReadOnlyList<AiConversationSummaryDto> Conversations, bool HasMore);
