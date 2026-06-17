using FamilyHub.Application.DTOs;

namespace FamilyHub.Application.Interfaces;

public interface ICalendarService
{
    Task<CalendarEventDto> CreateAsync(CreateCalendarEventRequest request, CancellationToken ct = default);
    Task<CalendarEventDto?> UpdateAsync(UpdateCalendarEventRequest request, CancellationToken ct = default);
    Task<bool> DeleteAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<CalendarEventDto>> GetEventsAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
    Task<IReadOnlyList<CalendarEventDto>> GetTodayAsync(CancellationToken ct = default);
    Task<IReadOnlyList<CalendarEventDto>> GetUpcomingAsync(int days = 7, CancellationToken ct = default);
    Task<IReadOnlyList<FreeWeekendDto>> FindFreeWeekendsAsync(int weeksAhead = 8, CancellationToken ct = default);
}

public interface IShoppingListService
{
    Task<ShoppingItemDto> AddAsync(string name, Guid? userId, CancellationToken ct = default);
    Task<bool> CompleteAsync(Guid id, CancellationToken ct = default);
    Task<bool> RemoveAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<ShoppingItemDto>> GetActiveAsync(CancellationToken ct = default);
    Task<IReadOnlyList<ShoppingItemDto>> GetPurchasedHistoryAsync(int days = 14, CancellationToken ct = default);
    Task<int> CleanupCompletedAsync(int olderThanDays, CancellationToken ct = default);
}

public interface IMealPlannerService
{
    Task<IReadOnlyList<MealPlanDto>> GetWeekAsync(DateOnly? weekStart = null, CancellationToken ct = default);
    Task<MealPlanDto> SetMealAsync(DayOfWeek day, string mealName, DateOnly? weekStart = null, CancellationToken ct = default);
    Task SetWeekAsync(IReadOnlyDictionary<DayOfWeek, string> meals, DateOnly? weekStart = null, CancellationToken ct = default);
}

public interface IRotaService
{
    Task<int> ImportAsync(Stream fileStream, string fileName, Guid? userId, CancellationToken ct = default);
    Task<int> ClearImportedShiftsAsync(string? familyMemberName = null, CancellationToken ct = default);
    Task<IReadOnlyList<ShiftDto>> GetShiftsAsync(DateOnly from, DateOnly to, string? familyMemberName = null, CancellationToken ct = default);
    Task SyncMidhunRoutineAsync(DateOnly from, DateOnly to, string? addedBy = null, string? source = null, CancellationToken ct = default);
}

public interface IFamilyVaultService
{
    Task<bool> HasPinAsync(Guid userId, CancellationToken ct = default);
    Task SetPinAsync(Guid userId, string pin, CancellationToken ct = default);
    Task<bool> VerifyPinAsync(Guid userId, string pin, CancellationToken ct = default);
    Task<IReadOnlyList<FamilyRecordDto>> GetRecordsAsync(Guid familyMemberId, bool reveal, CancellationToken ct = default);
    Task<FamilyRecordDto> UpsertRecordAsync(Guid familyMemberId, string recordType, string value, DateOnly? expiresAt, CancellationToken ct = default);
    Task<bool> DeleteRecordAsync(Guid recordId, CancellationToken ct = default);
    Task<IReadOnlyList<FamilyMemberDto>> GetFamilyMembersAsync(CancellationToken ct = default);
}

public interface IGoogleCalendarService
{
    Task SyncPendingEventsAsync(CancellationToken ct = default);
    Task<bool> IsConnectedAsync(Guid userId, CancellationToken ct = default);
    Task StoreRefreshTokenAsync(Guid userId, string refreshToken, CancellationToken ct = default);
}

public interface ISchedulingQueryService
{
    Task<IReadOnlyList<FreeWeekendDto>> FindMutualFreeWeekendsAsync(int weeksAhead = 8, bool ignoreChurchEvents = false, CancellationToken ct = default);
    Task<IReadOnlyList<FreeTimeSlotDto>> FindFreeEveningsAsync(int daysAhead = 14, CancellationToken ct = default);
    Task<int> CountAnnualLeaveDaysAsync(string familyMemberName, int year, CancellationToken ct = default);
}

public interface IAiService
{
    Task<Guid> GetOrCreateConversationIdAsync(Guid userId, Guid? conversationId, CancellationToken ct = default);
    IAsyncEnumerable<string> SendMessageStreamAsync(Guid userId, string message, Guid? conversationId, CancellationToken ct = default);
    Task<AiChatResponse> SendMessageAsync(Guid userId, string message, Guid? conversationId, CancellationToken ct = default);
    Task<AiConversationListDto> GetRecentConversationsAsync(Guid userId, int skip = 0, int limit = 10, CancellationToken ct = default);
    Task<IReadOnlyList<ChatMessageDto>?> GetConversationMessagesAsync(Guid userId, Guid conversationId, CancellationToken ct = default);
    Task<bool> DeleteConversationAsync(Guid userId, Guid conversationId, CancellationToken ct = default);
}

public interface IUserService
{
    Task<Guid?> GetUserIdByEmailAsync(string email, CancellationToken ct = default);
    Task UpsertFromGoogleAsync(string googleSubjectId, string email, string displayName, CancellationToken ct = default);
}

public interface IVaultSessionService
{
    bool IsVaultUnlocked(Guid userId);
    void UnlockVault(Guid userId);
    void LockVault(Guid userId);
}

public interface IFamilySettingsService
{
    Task<FamilySettingsDto> GetAsync(CancellationToken ct = default);
    Task<FamilySettingsDto> SetHomeAddressAsync(string address, CancellationToken ct = default);
    Task<FamilySettingsDto> EnsureCoordinatesAsync(CancellationToken ct = default);
}

public interface IWeatherService
{
    Task<WeatherSnapshotDto?> GetCurrentAsync(CancellationToken ct = default);
}
