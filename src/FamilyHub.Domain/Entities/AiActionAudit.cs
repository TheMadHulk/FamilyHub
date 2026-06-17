namespace FamilyHub.Domain.Entities;

public class AiActionAudit
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string ToolName { get; set; } = string.Empty;
    public string InputJson { get; set; } = string.Empty;
    public string ResultJson { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
