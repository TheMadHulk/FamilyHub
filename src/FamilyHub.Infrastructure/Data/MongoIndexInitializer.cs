using FamilyHub.Domain.Entities;
using MongoDB.Driver;

namespace FamilyHub.Infrastructure.Data;

public static class MongoIndexInitializer
{
    public static async Task EnsureIndexesAsync(FamilyHubDatabase db, CancellationToken ct = default)
    {
        await db.Users.Indexes.CreateOneAsync(
            new CreateIndexModel<User>(Builders<User>.IndexKeys.Ascending(u => u.GoogleSubjectId),
                new CreateIndexOptions { Unique = true }), cancellationToken: ct);
        await db.Users.Indexes.CreateOneAsync(
            new CreateIndexModel<User>(Builders<User>.IndexKeys.Ascending(u => u.Email),
                new CreateIndexOptions { Unique = true }), cancellationToken: ct);

        await db.CalendarEvents.Indexes.CreateOneAsync(
            new CreateIndexModel<CalendarEvent>(Builders<CalendarEvent>.IndexKeys.Ascending(e => e.StartUtc)),
            cancellationToken: ct);

        await db.Shifts.Indexes.CreateOneAsync(
            new CreateIndexModel<Shift>(Builders<Shift>.IndexKeys
                .Ascending(s => s.FamilyMemberId).Ascending(s => s.Date)),
            cancellationToken: ct);

        await db.MealPlans.Indexes.CreateOneAsync(
            new CreateIndexModel<MealPlan>(Builders<MealPlan>.IndexKeys
                .Ascending(m => m.WeekStartDate).Ascending(m => m.DayOfWeek),
                new CreateIndexOptions { Unique = true }),
            cancellationToken: ct);

        await db.FamilyRecords.Indexes.CreateOneAsync(
            new CreateIndexModel<FamilyRecord>(Builders<FamilyRecord>.IndexKeys
                .Ascending(r => r.FamilyMemberId).Ascending(r => r.RecordType),
                new CreateIndexOptions { Unique = true }),
            cancellationToken: ct);

        await db.AiConversations.Indexes.CreateOneAsync(
            new CreateIndexModel<AiConversation>(Builders<AiConversation>.IndexKeys
                .Ascending(c => c.UserId).Descending(c => c.UpdatedAt)),
            cancellationToken: ct);
    }
}
