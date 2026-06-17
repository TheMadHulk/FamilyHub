using FamilyHub.Domain.Enums;

namespace FamilyHub.Domain.Entities;

public class FamilyRecord
{
    public Guid Id { get; set; }
    public Guid FamilyMemberId { get; set; }
    public FamilyRecordType RecordType { get; set; }
    public string EncryptedValue { get; set; } = string.Empty;
    public DateOnly? ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
