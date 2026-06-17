namespace FamilyHub.Domain.Entities;

public class AiConversation
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string MessagesJson { get; set; } = "[]";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
