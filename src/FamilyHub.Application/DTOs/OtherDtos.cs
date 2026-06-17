namespace FamilyHub.Application.DTOs;

public record ShoppingItemDto(Guid Id, string Name, bool IsCompleted, DateTime CreatedAt, DateTime? CompletedAt);

public record MealPlanDto(DayOfWeek DayOfWeek, string MealName, DateOnly WeekStartDate);

public record ShiftDto(
    Guid Id,
    string FamilyMemberName,
    DateOnly Date,
    string ShiftType,
    string? CustomLabel);

public record FamilyRecordDto(
    Guid Id,
    string FamilyMemberName,
    string RecordType,
    string MaskedValue,
    DateOnly? ExpiresAt);

public record FamilyMemberDto(Guid Id, string Name, string Role);
