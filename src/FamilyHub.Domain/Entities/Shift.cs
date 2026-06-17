using FamilyHub.Domain.Enums;

namespace FamilyHub.Domain.Entities;

public class Shift
{
    public Guid Id { get; set; }
    public Guid FamilyMemberId { get; set; }
    public DateOnly Date { get; set; }
    public ShiftType ShiftType { get; set; }
    public string? CustomLabel { get; set; }
    public Guid? SourceImportId { get; set; }
}
