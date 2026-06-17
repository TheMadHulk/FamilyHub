namespace FamilyHub.Domain.Entities;

public class RotaImport
{
    public Guid Id { get; set; }
    public string FileName { get; set; } = string.Empty;
    public DateTime ImportedAt { get; set; } = DateTime.UtcNow;
    public int ParsedShiftCount { get; set; }
    public Guid? ImportedByUserId { get; set; }
}
