using FamilyHub.Application.Interfaces;
using FamilyHub.Infrastructure.Data;
using MongoDB.Driver;
using Quartz;
using Microsoft.Extensions.Logging;

namespace FamilyHub.Infrastructure.Jobs;

[DisallowConcurrentExecution]
public class GoogleCalendarSyncJob(IGoogleCalendarService googleCalendarService, ILogger<GoogleCalendarSyncJob> logger) : IJob
{
    public async Task Execute(IJobExecutionContext context)
    {
        logger.LogInformation("Running Google Calendar sync job");
        await googleCalendarService.SyncPendingEventsAsync(context.CancellationToken);
    }
}

[DisallowConcurrentExecution]
public class CleanupJob(
    IShoppingListService shoppingListService,
    FamilyHubDatabase db,
    ILogger<CleanupJob> logger) : IJob
{
    public async Task Execute(IJobExecutionContext context)
    {
        logger.LogInformation("Running cleanup job");
        var removed = await shoppingListService.CleanupCompletedAsync(30, context.CancellationToken);
        var cutoff = DateTime.UtcNow.AddDays(-30);
        var result = await db.AiConversations.DeleteManyAsync(c => c.UpdatedAt < cutoff, context.CancellationToken);
        logger.LogInformation("Cleanup removed {Shopping} shopping items and {Conversations} conversations",
            removed, result.DeletedCount);
    }
}

[DisallowConcurrentExecution]
public class ReminderJob(ILogger<ReminderJob> logger) : IJob
{
    public Task Execute(IJobExecutionContext context)
    {
        logger.LogInformation("Reminder job ran — appointments surfaced on dashboard in V1");
        return Task.CompletedTask;
    }
}
