namespace FamilyHub.Application.DTOs;

public record CalendarEventDto(
    Guid Id,
    string Title,
    string? Description,
    DateTime StartUtc,
    DateTime EndUtc,
    bool AllDay,
    string EventType,
    string? FamilyMemberName,
    DateTime CreatedAt,
    string? AddedBy,
    string? Source);

public record CreateCalendarEventRequest(
    string Title,
    string? Description,
    DateTime StartUtc,
    DateTime EndUtc,
    bool AllDay,
    string EventType,
    string? FamilyMemberName,
    string? AddedBy,
    string? Source);

public record UpdateCalendarEventRequest(
    Guid Id,
    string? Title,
    string? Description,
    DateTime? StartUtc,
    DateTime? EndUtc,
    bool? AllDay,
    string? EventType,
    string? FamilyMemberName);

public record FreeWeekendDto(DateOnly Saturday, DateOnly Sunday, string Reason);

public record FreeTimeSlotDto(DateOnly Date, string Period, string Reason);
