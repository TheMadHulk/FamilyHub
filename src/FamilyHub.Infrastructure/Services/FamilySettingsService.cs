using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using FamilyHub.Application.DTOs;
using FamilyHub.Application.Interfaces;
using FamilyHub.Domain.Entities;
using FamilyHub.Infrastructure.Data;
using MongoDB.Driver;

namespace FamilyHub.Infrastructure;

public class FamilySettingsService(
    FamilyHubDatabase db,
    IHttpClientFactory httpClientFactory) : IFamilySettingsService
{
    public async Task<FamilySettingsDto> GetAsync(CancellationToken ct = default)
    {
        var settings = await GetOrCreateAsync(ct);
        return ToDto(settings);
    }

    public async Task<FamilySettingsDto> SetHomeAddressAsync(string address, CancellationToken ct = default)
    {
        var trimmed = address.Trim();
        var settings = await GetOrCreateAsync(ct);
        settings.HomeAddress = trimmed;
        settings.UpdatedAt = DateTime.UtcNow;

        if (!string.IsNullOrWhiteSpace(trimmed))
        {
            var coords = await GeocodeAsync(trimmed, ct);
            settings.Latitude = coords?.Latitude;
            settings.Longitude = coords?.Longitude;
        }
        else
        {
            settings.Latitude = null;
            settings.Longitude = null;
        }

        await SaveAsync(settings, ct);
        return ToDto(settings);
    }

    public async Task<FamilySettingsDto> EnsureCoordinatesAsync(CancellationToken ct = default)
    {
        var settings = await GetOrCreateAsync(ct);
        if (string.IsNullOrWhiteSpace(settings.HomeAddress) || settings.Latitude is not null)
            return ToDto(settings);

        var coords = await GeocodeAsync(settings.HomeAddress, ct);
        if (coords is null) return ToDto(settings);

        settings.Latitude = coords.Latitude;
        settings.Longitude = coords.Longitude;
        settings.UpdatedAt = DateTime.UtcNow;
        await SaveAsync(settings, ct);
        return ToDto(settings);
    }

    private async Task SaveAsync(FamilySettings settings, CancellationToken ct) =>
        await db.FamilySettings.ReplaceOneAsync(
            s => s.Id == FamilySettings.SingletonId, settings, new ReplaceOptions { IsUpsert = true }, ct);

    private async Task<FamilySettings> GetOrCreateAsync(CancellationToken ct)
    {
        var settings = await db.FamilySettings
            .Find(s => s.Id == FamilySettings.SingletonId)
            .FirstOrDefaultAsync(ct);

        if (settings is not null) return settings;

        settings = new FamilySettings();
        await db.FamilySettings.InsertOneAsync(settings, cancellationToken: ct);
        return settings;
    }

    private async Task<GeoResult?> GeocodeAsync(string address, CancellationToken ct)
    {
        foreach (var query in BuildGeocodeQueries(address))
        {
            var openMeteo = await GeocodeOpenMeteoAsync(query, ct);
            if (openMeteo is not null) return openMeteo;

            var nominatim = await GeocodeNominatimAsync(query, ct);
            if (nominatim is not null) return nominatim;
        }

        return null;
    }

    private static IEnumerable<string> BuildGeocodeQueries(string address)
    {
        yield return address;
        var parts = address.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > 1)
            yield return parts[^1];
        if (parts.Length > 2)
            yield return string.Join(", ", parts.Skip(1));
    }

    private async Task<GeoResult?> GeocodeOpenMeteoAsync(string query, CancellationToken ct)
    {
        try
        {
            var client = httpClientFactory.CreateClient();
            var url =
                $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(query)}&count=1&language=en&format=json";
            var response = await client.GetFromJsonAsync<GeoResponse>(url, ct);
            var result = response?.Results?.FirstOrDefault();
            return result is null ? null : new GeoResult(result.Latitude, result.Longitude);
        }
        catch
        {
            return null;
        }
    }

    private async Task<GeoResult?> GeocodeNominatimAsync(string query, CancellationToken ct)
    {
        try
        {
            var client = httpClientFactory.CreateClient();
            client.DefaultRequestHeaders.UserAgent.ParseAdd("FamilyHub/1.0");
            var url =
                $"https://nominatim.openstreetmap.org/search?q={Uri.EscapeDataString(query)}&format=json&limit=1";
            var results = await client.GetFromJsonAsync<List<NominatimEntry>>(url, ct);
            var result = results?.FirstOrDefault();
            if (result is null) return null;
            if (!double.TryParse(result.Lat, NumberStyles.Float, CultureInfo.InvariantCulture, out var lat)) return null;
            if (!double.TryParse(result.Lon, NumberStyles.Float, CultureInfo.InvariantCulture, out var lon)) return null;
            return new GeoResult(lat, lon);
        }
        catch
        {
            return null;
        }
    }

    private static FamilySettingsDto ToDto(FamilySettings settings) =>
        new(settings.HomeAddress, settings.Latitude, settings.Longitude, settings.UpdatedAt);

    private sealed record GeoResult(double Latitude, double Longitude);

    private sealed class GeoResponse
    {
        [JsonPropertyName("results")]
        public List<GeoEntry>? Results { get; set; }
    }

    private sealed class GeoEntry
    {
        [JsonPropertyName("latitude")]
        public double Latitude { get; set; }

        [JsonPropertyName("longitude")]
        public double Longitude { get; set; }
    }

    private sealed class NominatimEntry
    {
        [JsonPropertyName("lat")]
        public string Lat { get; set; } = string.Empty;

        [JsonPropertyName("lon")]
        public string Lon { get; set; } = string.Empty;
    }
}
