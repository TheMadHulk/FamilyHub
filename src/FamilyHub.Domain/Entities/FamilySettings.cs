namespace FamilyHub.Domain.Entities;

public class FamilySettings
{
    public const string SingletonId = "family-settings";

    public string Id { get; set; } = SingletonId;
    public string HomeAddress { get; set; } = string.Empty;
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
