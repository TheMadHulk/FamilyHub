namespace FamilyHub.Application.DTOs;

public record FamilySettingsDto(
    string HomeAddress,
    double? Latitude,
    double? Longitude,
    DateTime? UpdatedAt);

public record WeatherSnapshotDto(
    string? HomeAddress,
    double? TemperatureC,
    int? WeatherCode,
    string Summary,
    string WeatherKind,
    double? WindSpeedKmh,
    bool IsWindy)
{
    public bool HasAddress => !string.IsNullOrWhiteSpace(HomeAddress);
    public bool HasWeather => TemperatureC.HasValue && WeatherCode.HasValue;
}
