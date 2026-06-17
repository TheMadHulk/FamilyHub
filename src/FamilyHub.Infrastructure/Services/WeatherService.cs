using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using FamilyHub.Application.DTOs;
using FamilyHub.Application.Interfaces;
using FamilyHub.Infrastructure.Weather;
using Microsoft.Extensions.Caching.Memory;

namespace FamilyHub.Infrastructure;

public class WeatherService(
    IFamilySettingsService settingsService,
    IHttpClientFactory httpClientFactory,
    IMemoryCache cache) : IWeatherService
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(20);

    public async Task<WeatherSnapshotDto?> GetCurrentAsync(CancellationToken ct = default)
    {
        var settings = await settingsService.GetAsync(ct);
        if (string.IsNullOrWhiteSpace(settings.HomeAddress))
        {
            return new WeatherSnapshotDto(null, null, null, string.Empty, "none", null, false);
        }

        if (settings.Latitude is null || settings.Longitude is null)
            settings = await settingsService.EnsureCoordinatesAsync(ct);

        if (settings.Latitude is null || settings.Longitude is null)
        {
            return new WeatherSnapshotDto(
                settings.HomeAddress, null, null, "Could not locate address for weather", "none", null, false);
        }

        var cacheKey = $"weather:{settings.Latitude:F3}:{settings.Longitude:F3}";
        if (cache.TryGetValue(cacheKey, out WeatherSnapshotDto? cached) && cached is not null)
            return cached with { HomeAddress = settings.HomeAddress };

        try
        {
            var client = httpClientFactory.CreateClient();
            var url = string.Create(CultureInfo.InvariantCulture,
                $"https://api.open-meteo.com/v1/forecast?latitude={settings.Latitude}&longitude={settings.Longitude}&current=temperature_2m,weather_code,wind_speed_10m&timezone=Europe%2FLondon");
            var response = await client.GetFromJsonAsync<ForecastResponse>(url, ct);
            var current = response?.Current;
            if (current is null)
            {
                return new WeatherSnapshotDto(
                    settings.HomeAddress, null, null, "Weather unavailable", "none", null, false);
            }

            var (summary, kind) = WeatherCodes.Describe(current.WeatherCode);
            var windy = WeatherCodes.IsWindy(current.WindSpeedKmh);
            if (windy && kind is "sunny" or "partly-cloudy")
                kind = "windy";

            var snapshot = new WeatherSnapshotDto(
                settings.HomeAddress,
                current.TemperatureC,
                current.WeatherCode,
                summary,
                kind,
                current.WindSpeedKmh,
                windy);

            cache.Set(cacheKey, snapshot, CacheDuration);
            return snapshot;
        }
        catch
        {
            return new WeatherSnapshotDto(
                settings.HomeAddress, null, null, "Weather unavailable", "none", null, false);
        }
    }

    private sealed class ForecastResponse
    {
        [JsonPropertyName("current")]
        public CurrentWeather? Current { get; set; }
    }

    private sealed class CurrentWeather
    {
        [JsonPropertyName("temperature_2m")]
        public double TemperatureC { get; set; }

        [JsonPropertyName("weather_code")]
        public int WeatherCode { get; set; }

        [JsonPropertyName("wind_speed_10m")]
        public double WindSpeedKmh { get; set; }
    }
}
