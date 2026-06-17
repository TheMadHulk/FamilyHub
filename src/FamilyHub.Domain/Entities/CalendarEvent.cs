using FamilyHub.Domain.Enums;

namespace FamilyHub.Domain.Entities;

public class CalendarEvent
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public bool AllDay { get; set; }
    public CalendarEventType EventType { get; set; }
    public Guid? FamilyMemberId { get; set; }
    public bool SyncToGoogle { get; set; }
    public string? GoogleEventId { get; set; }
    public DateTime? LastSyncedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? AddedBy { get; set; }
    public string? Source { get; set; }
}
