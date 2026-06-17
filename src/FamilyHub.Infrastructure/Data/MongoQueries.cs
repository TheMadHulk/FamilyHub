using FamilyHub.Domain.Entities;
using MongoDB.Driver;

namespace FamilyHub.Infrastructure.Data;

internal static class MongoQueries
{
    public static async Task<FamilyMember?> FindMemberByNameAsync(
        FamilyHubDatabase db, string name, CancellationToken ct = default)
    {
        var members = await db.FamilyMembers.Find(_ => true).ToListAsync(ct);
        return members.FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    public static async Task<string?> GetMemberNameAsync(
        FamilyHubDatabase db, Guid? memberId, CancellationToken ct = default)
    {
        if (memberId is null) return null;
        var member = await db.FamilyMembers.Find(m => m.Id == memberId).FirstOrDefaultAsync(ct);
        return member?.Name;
    }

    public static async Task<Dictionary<Guid, string>> GetMemberNamesAsync(
        FamilyHubDatabase db, IEnumerable<Guid?> memberIds, CancellationToken ct = default)
    {
        var ids = memberIds.Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
        if (ids.Count == 0) return [];

        var members = await db.FamilyMembers.Find(m => ids.Contains(m.Id)).ToListAsync(ct);
        return members.ToDictionary(m => m.Id, m => m.Name);
    }
}
