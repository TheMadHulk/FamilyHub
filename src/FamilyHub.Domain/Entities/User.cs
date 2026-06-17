namespace FamilyHub.Domain.Entities;

public class User
{
    public Guid Id { get; set; }
    public string GoogleSubjectId { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? VaultPinHash { get; set; }
    public string? GoogleRefreshToken { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
