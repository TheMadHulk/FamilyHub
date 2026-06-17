using System.Globalization;
using System.Text.Json;
using FamilyHub.Application;
using FamilyHub.Application.DTOs;
using FamilyHub.Application.Interfaces;
using FamilyHub.Domain.Entities;
using FamilyHub.Infrastructure.Data;
using MongoDB.Driver;

namespace FamilyHub.Infrastructure;

public interface IAiToolExecutor
{
    Task<string> ExecuteAsync(Guid userId, string toolName, string argumentsJson, CancellationToken ct = default);
    IReadOnlyList<object> GetToolDefinitions();
}

public class AiToolExecutor(
    ICalendarService calendarService,
    IShoppingListService shoppingListService,
    IMealPlannerService mealPlannerService,
    IRotaService rotaService,
    ISchedulingQueryService schedulingQueryService,
    IFamilyVaultService familyVaultService,
    IFamilySettingsService familySettingsService,
    IWeatherService weatherService,
    IVaultSessionService vaultSessionService,
    FamilyHubDatabase db) : IAiToolExecutor
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public IReadOnlyList<object> GetToolDefinitions() =>
    [
        Tool("CreateCalendarEvent", "Create a calendar event or book leave/appointment. For Binta leave, set midhunAlsoOff when Midhun is off too; otherwise omit or set false for his default weekday pattern.",
            new { type = "object", properties = new {
                title = Prop("string", "Event title"),
                description = Prop("string", "Optional description"),
                startUtc = Prop("string", "ISO 8601 start datetime UTC"),
                endUtc = Prop("string", "ISO 8601 end datetime UTC"),
                allDay = Prop("boolean", "Whether all-day event"),
                eventType = Prop("string", "Leave, Appointment, Birthday, etc."),
                familyMemberName = Prop("string", "Family member name if applicable"),
                midhunAlsoOff = Prop("boolean", "When booking Binta leave: true if Midhun is also off those days; false/omit to keep his default Mon/Wed/Fri office, Tue/Thu WFH pattern"),
                source = Prop("string", "Source of event creation: ai")
            }, required = new[] { "title", "startUtc", "endUtc", "eventType" } }),
        Tool("UpdateCalendarEvent", "Update an existing calendar event",
            new { type = "object", properties = new {
                id = Prop("string", "Event GUID"),
                title = Prop("string", "New title"),
                startUtc = Prop("string", "ISO 8601 start"),
                endUtc = Prop("string", "ISO 8601 end"),
                eventType = Prop("string", "Event type")
            }, required = new[] { "id" } }),
        Tool("DeleteCalendarEvent", "Delete a calendar event", new { type = "object", properties = new {
            id = Prop("string", "Event GUID")
        }, required = new[] { "id" } }),
        Tool("GetCalendarEvents", "Get calendar events in a date range. Prefer period for relative ranges (matches UI calendar).",
            new { type = "object", properties = new {
                period = Prop("string", "Relative range: this_week, next_week, this_month, or next_month (Mon–Sun weeks, UK calendar months)"),
                fromUtc = Prop("string", "Range start ISO 8601 (only if period is not set)"),
                toUtc = Prop("string", "Range end ISO 8601 (only if period is not set)")
            } }),
        Tool("GetUpcomingAppointments", "Get upcoming appointments",
            new { type = "object", properties = new {
                days = Prop("integer", "Number of days ahead", 7)
            } }),
        Tool("FindFreeWeekends", "Find weekends with no calendar events",
            new { type = "object", properties = new {
                weeksAhead = Prop("integer", "Weeks to search", 8)
            } }),
        Tool("FindMutualFreeTime", "Find weekends when both partners are free",
            new { type = "object", properties = new {
                weeksAhead = Prop("integer", "Weeks to search", 8)
            } }),
        Tool("AddShoppingItem", "Add item to shopping list",
            new { type = "object", properties = new {
                name = Prop("string", "Item name")
            }, required = new[] { "name" } }),
        Tool("CompleteShoppingItem", "Mark shopping item complete",
            new { type = "object", properties = new {
                name = Prop("string", "Item name to complete")
            }, required = new[] { "name" } }),
        Tool("RemoveShoppingItem", "Remove item from shopping list",
            new { type = "object", properties = new {
                name = Prop("string", "Item name to remove")
            }, required = new[] { "name" } }),
        Tool("GetShoppingList", "Get active shopping list items", new { type = "object", properties = new { } }),
        Tool("UpdateMealPlan", "Set meal for a day of the week",
            new { type = "object", properties = new {
                dayOfWeek = Prop("string", "Monday, Tuesday, etc."),
                mealName = Prop("string", "Meal name")
            }, required = new[] { "dayOfWeek", "mealName" } }),
        Tool("GetMealPlan", "Get the meal plan for this calendar week (Mon–Sun, UK)", new { type = "object", properties = new { } }),
        Tool("GetShifts", "Get NHS rota shifts",
            new { type = "object", properties = new {
                from = Prop("string", "Start date YYYY-MM-DD"),
                to = Prop("string", "End date YYYY-MM-DD"),
                familyMemberName = Prop("string", "Family member name", "Binta")
            }, required = new[] { "from", "to" } }),
        Tool("GetFamilyRecord", "Get a family vault record (requires vault PIN session)",
            new { type = "object", properties = new {
                familyMemberName = Prop("string", "Family member name"),
                recordType = Prop("string", "NhsNumber, PassportNumber, etc.")
            }, required = new[] { "familyMemberName", "recordType" } }),
        Tool("SetHomeAddress", "Save the family home address used for weather and dashboard",
            new { type = "object", properties = new {
                address = Prop("string", "Full home address or city, e.g. London, UK")
            }, required = new[] { "address" } }),
        Tool("GetHomeWeather", "Get current weather for the saved home address",
            new { type = "object", properties = new { } })
    ];

    public async Task<string> ExecuteAsync(Guid userId, string toolName, string argumentsJson, CancellationToken ct = default)
    {
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);
        var root = doc.RootElement;
        object result = toolName switch
        {
            "CreateCalendarEvent" => await CreateCalendarEventAsync(userId, root, ct),
            "UpdateCalendarEvent" => await calendarService.UpdateAsync(new(
                Guid.Parse(GetString(root, "id")!),
                GetString(root, "title"),
                GetString(root, "description"),
                ParseDateTime(root, "startUtc"),
                ParseDateTime(root, "endUtc"),
                GetBool(root, "allDay"),
                GetString(root, "eventType"),
                GetString(root, "familyMemberName")), ct),
            "DeleteCalendarEvent" => await calendarService.DeleteAsync(Guid.Parse(GetString(root, "id")!), ct),
            "GetCalendarEvents" => await GetCalendarEventsAsync(root, ct),
            "GetUpcomingAppointments" => await calendarService.GetUpcomingAsync(
                root.TryGetProperty("days", out var d) ? d.GetInt32() : 7, ct),
            "FindFreeWeekends" => await calendarService.FindFreeWeekendsAsync(
                root.TryGetProperty("weeksAhead", out var w) ? w.GetInt32() : 8, ct),
            "FindMutualFreeTime" => await schedulingQueryService.FindMutualFreeWeekendsAsync(
                root.TryGetProperty("weeksAhead", out var mw) ? mw.GetInt32() : 8, ct),
            "AddShoppingItem" => await shoppingListService.AddAsync(GetString(root, "name")!, userId, ct),
            "CompleteShoppingItem" => await CompleteShoppingByNameAsync(GetString(root, "name")!, ct),
            "RemoveShoppingItem" => await RemoveShoppingByNameAsync(GetString(root, "name")!, ct),
            "GetShoppingList" => await shoppingListService.GetActiveAsync(ct),
            "UpdateMealPlan" => await mealPlannerService.SetMealAsync(
                Enum.Parse<DayOfWeek>(GetString(root, "dayOfWeek")!, true),
                GetString(root, "mealName")!, null, ct),
            "GetMealPlan" => await mealPlannerService.GetWeekAsync(null, ct),
            "GetShifts" => await rotaService.GetShiftsAsync(
                DateOnly.Parse(GetString(root, "from")!),
                DateOnly.Parse(GetString(root, "to")!),
                GetString(root, "familyMemberName"), ct),
            "GetFamilyRecord" => await GetFamilyRecordAsync(userId, root, ct),
            "SetHomeAddress" => await familySettingsService.SetHomeAddressAsync(GetString(root, "address")!, ct),
            "GetHomeWeather" => await weatherService.GetCurrentAsync(ct) ?? (object)new { message = "Weather unavailable." },
            _ => new { error = $"Unknown tool: {toolName}" }
        };

        var resultJson = JsonSerializer.Serialize(result, JsonOptions);
        var audit = new AiActionAudit
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            ToolName = toolName,
            InputJson = argumentsJson,
            ResultJson = resultJson
        };
        await db.AiActionAudits.InsertOneAsync(audit, cancellationToken: ct);
        return resultJson;
    }

    private async Task<object> GetFamilyRecordAsync(Guid userId, JsonElement root, CancellationToken ct)
    {
        if (!vaultSessionService.IsVaultUnlocked(userId))
            return new { error = "Vault is locked. User must enter PIN on the Vault page first." };

        var memberName = GetString(root, "familyMemberName")!;
        var recordType = GetString(root, "recordType")!;
        var members = await familyVaultService.GetFamilyMembersAsync(ct);
        var member = members.FirstOrDefault(m => m.Name.Equals(memberName, StringComparison.OrdinalIgnoreCase));
        if (member is null) return new { error = "Family member not found." };

        var records = await familyVaultService.GetRecordsAsync(member.Id, reveal: true, ct);
        var record = records.FirstOrDefault(r => r.RecordType.Equals(recordType, StringComparison.OrdinalIgnoreCase));
        return record ?? (object)new { error = "Record not found." };
    }

    private async Task<IReadOnlyList<CalendarEventDto>> GetCalendarEventsAsync(JsonElement root, CancellationToken ct)
    {
        if (FamilyCalendarPeriods.TryResolve(GetString(root, "period"), out var period))
        {
            var (fromUtc, toUtc) = FamilyCalendarPeriods.ToQueryRange(period);
            return await calendarService.GetEventsAsync(fromUtc, toUtc, ct);
        }

        var from = ParseDateTime(root, "fromUtc") ?? DateTime.UtcNow;
        var to = ParseDateTime(root, "toUtc") ?? from.AddDays(7);
        return await calendarService.GetEventsAsync(from, to, ct);
    }

    private async Task<CalendarEventDto> CreateCalendarEventAsync(Guid userId, JsonElement root, CancellationToken ct)
    {
        var user = await db.Users.Find(u => u.Id == userId).FirstOrDefaultAsync(ct);
        var addedBy = !string.IsNullOrWhiteSpace(user?.DisplayName)
            ? user.DisplayName
            : !string.IsNullOrWhiteSpace(user?.Email)
                ? user.Email
                : "Unknown";

        var familyMemberName = GetString(root, "familyMemberName");
        var eventType = GetString(root, "eventType") ?? "FamilyEvent";
        var startUtc = ParseDateTime(root, "startUtc") ?? DateTime.UtcNow;
        var endUtc = ParseDateTime(root, "endUtc") ?? DateTime.UtcNow.AddHours(1);
        var midhunAlsoOff = GetBool(root, "midhunAlsoOff") ?? false;

        var created = await calendarService.CreateAsync(new(
            GetString(root, "title") ?? "Event",
            GetString(root, "description"),
            startUtc,
            endUtc,
            GetBool(root, "allDay") ?? false,
            eventType,
            familyMemberName,
            addedBy,
            GetString(root, "source") ?? CalendarEventSources.Ai), ct);

        if (midhunAlsoOff
            && eventType.Equals("Leave", StringComparison.OrdinalIgnoreCase)
            && familyMemberName?.Equals("Binta", StringComparison.OrdinalIgnoreCase) == true)
        {
            await calendarService.CreateAsync(new(
                "Annual Leave",
                null,
                startUtc,
                endUtc,
                true,
                "Leave",
                "Midhun",
                addedBy,
                GetString(root, "source") ?? CalendarEventSources.Ai), ct);

            var from = DateOnly.FromDateTime(startUtc);
            var to = DateOnly.FromDateTime(endUtc <= startUtc ? startUtc : endUtc.AddSeconds(-1));
            await rotaService.SyncMidhunRoutineAsync(from, to, addedBy, CalendarEventSources.Ai, ct);
        }

        return created;
    }

    private async Task<bool> CompleteShoppingByNameAsync(string name, CancellationToken ct)
    {
        var items = await shoppingListService.GetActiveAsync(ct);
        var item = items.FirstOrDefault(i => i.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        return item is not null && await shoppingListService.CompleteAsync(item.Id, ct);
    }

    private async Task<bool> RemoveShoppingByNameAsync(string name, CancellationToken ct)
    {
        var items = await shoppingListService.GetActiveAsync(ct);
        var item = items.FirstOrDefault(i => i.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        return item is not null && await shoppingListService.RemoveAsync(item.Id, ct);
    }

    private static object Tool(string name, string description, object parameters) => new
    {
        type = "function",
        function = new { name, description, parameters }
    };

    private static object Prop(string type, string description, object? defaultValue = null) =>
        defaultValue is null
            ? new { type, description }
            : new { type, description, @default = defaultValue };

    private static string? GetString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;

    private static bool? GetBool(JsonElement root, string name) =>
        root.TryGetProperty(name, out var el) && (el.ValueKind == JsonValueKind.True || el.ValueKind == JsonValueKind.False) ? el.GetBoolean() : null;

    private static DateTime? ParseDateTime(JsonElement root, string name)
    {
        var s = GetString(root, name);
        if (string.IsNullOrWhiteSpace(s))
            return null;

        if (DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dto))
            return dto.UtcDateTime;

        if (!DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            return null;

        if (dt.Kind == DateTimeKind.Utc)
            return dt;

        if (dt.Kind == DateTimeKind.Local)
            return dt.ToUniversalTime();

        // Treat unspecified timestamps as local wall-clock times entered by users/AI.
        return DateTime.SpecifyKind(dt, DateTimeKind.Local).ToUniversalTime();
    }
}
