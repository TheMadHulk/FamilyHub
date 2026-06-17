using FamilyHub.Application.Interfaces;
using FamilyHub.Application.Options;
using FamilyHub.Domain.Enums;
using FamilyHub.Infrastructure.Data;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Flows;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Calendar.v3.Data;
using Google.Apis.Services;
using GoogleCalendarApi = Google.Apis.Calendar.v3.CalendarService;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace FamilyHub.Infrastructure;

public class GoogleCalendarService(
    FamilyHubDatabase db,
    IOptions<GoogleOptions> googleOptions,
    ILogger<GoogleCalendarService> logger) : IGoogleCalendarService
{
    private static readonly HashSet<CalendarEventType> SyncableTypes =
    [
        CalendarEventType.Appointment,
        CalendarEventType.Leave,
        CalendarEventType.Birthday,
        CalendarEventType.Anniversary,
        CalendarEventType.Holiday,
        CalendarEventType.SchoolActivity,
        CalendarEventType.MedicalAppointment
    ];

    public async Task SyncPendingEventsAsync(CancellationToken ct = default)
    {
        var user = await db.Users.Find(u => u.GoogleRefreshToken != null).FirstOrDefaultAsync(ct);
        if (user?.GoogleRefreshToken is null)
        {
            logger.LogDebug("No Google refresh token configured; skipping calendar sync.");
            return;
        }

        var service = CreateGoogleApiClient(user.GoogleRefreshToken);
        var pending = await db.CalendarEvents
            .Find(e => e.SyncToGoogle && SyncableTypes.Contains(e.EventType)
                && (e.GoogleEventId == null || e.LastSyncedAt == null || e.LastSyncedAt < e.CreatedAt))
            .ToListAsync(ct);

        foreach (var evt in pending)
        {
            try
            {
                var gEvent = new Event
                {
                    Summary = evt.Title,
                    Description = evt.Description,
                    Start = evt.AllDay
                        ? new EventDateTime { Date = evt.StartUtc.ToString("yyyy-MM-dd") }
                        : new EventDateTime { DateTimeDateTimeOffset = evt.StartUtc },
                    End = evt.AllDay
                        ? new EventDateTime { Date = evt.EndUtc.ToString("yyyy-MM-dd") }
                        : new EventDateTime { DateTimeDateTimeOffset = evt.EndUtc }
                };

                if (evt.GoogleEventId is null)
                {
                    var created = await service.Events.Insert(gEvent, googleOptions.Value.CalendarId).ExecuteAsync(ct);
                    evt.GoogleEventId = created.Id;
                }
                else
                {
                    await service.Events.Update(gEvent, googleOptions.Value.CalendarId, evt.GoogleEventId).ExecuteAsync(ct);
                }

                evt.LastSyncedAt = DateTime.UtcNow;
                await db.CalendarEvents.ReplaceOneAsync(e => e.Id == evt.Id, evt, cancellationToken: ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to sync event {EventId}", evt.Id);
            }
        }
    }

    public async Task<bool> IsConnectedAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await db.Users.Find(u => u.Id == userId).FirstOrDefaultAsync(ct);
        return user?.GoogleRefreshToken is not null;
    }

    public async Task StoreRefreshTokenAsync(Guid userId, string refreshToken, CancellationToken ct = default)
    {
        var user = await db.Users.Find(u => u.Id == userId).FirstAsync(ct);
        user.GoogleRefreshToken = refreshToken;
        await db.Users.ReplaceOneAsync(u => u.Id == userId, user, cancellationToken: ct);
    }

    private GoogleCalendarApi CreateGoogleApiClient(string refreshToken)
    {
        var credential = new UserCredential(
            new GoogleAuthorizationCodeFlow(new GoogleAuthorizationCodeFlow.Initializer
            {
                ClientSecrets = new ClientSecrets
                {
                    ClientId = googleOptions.Value.ClientId,
                    ClientSecret = googleOptions.Value.ClientSecret
                },
                Scopes = [GoogleCalendarApi.Scope.Calendar]
            }),
            "user",
            new TokenResponse { RefreshToken = refreshToken });

        return new GoogleCalendarApi(new BaseClientService.Initializer
        {
            HttpClientInitializer = credential,
            ApplicationName = "Family Hub"
        });
    }
}
