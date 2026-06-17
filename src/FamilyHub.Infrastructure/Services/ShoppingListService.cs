using FamilyHub.Application.DTOs;
using FamilyHub.Application.Interfaces;
using FamilyHub.Domain.Entities;
using FamilyHub.Infrastructure.Data;
using MongoDB.Driver;

namespace FamilyHub.Infrastructure;

public class ShoppingListService(FamilyHubDatabase db) : IShoppingListService
{
    public async Task<ShoppingItemDto> AddAsync(string name, Guid? userId, CancellationToken ct = default)
    {
        var item = new ShoppingItem
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            AddedByUserId = userId
        };
        await db.ShoppingItems.InsertOneAsync(item, cancellationToken: ct);
        return ToDto(item);
    }

    public async Task<bool> CompleteAsync(Guid id, CancellationToken ct = default)
    {
        var item = await db.ShoppingItems.Find(i => i.Id == id).FirstOrDefaultAsync(ct);
        if (item is null) return false;
        item.IsCompleted = true;
        item.CompletedAt = DateTime.UtcNow;
        await db.ShoppingItems.ReplaceOneAsync(i => i.Id == id, item, cancellationToken: ct);
        return true;
    }

    public async Task<bool> RemoveAsync(Guid id, CancellationToken ct = default)
    {
        var result = await db.ShoppingItems.DeleteOneAsync(i => i.Id == id, ct);
        return result.DeletedCount > 0;
    }

    public async Task<IReadOnlyList<ShoppingItemDto>> GetActiveAsync(CancellationToken ct = default)
    {
        var items = await db.ShoppingItems
            .Find(i => !i.IsCompleted)
            .SortBy(i => i.CreatedAt)
            .ToListAsync(ct);
        return items.Select(ToDto).ToList();
    }

    public async Task<IReadOnlyList<ShoppingItemDto>> GetPurchasedHistoryAsync(int days = 14, CancellationToken ct = default)
    {
        var cutoff = DateTime.UtcNow.AddDays(-Math.Max(1, days));
        var items = await db.ShoppingItems
            .Find(i => i.IsCompleted && i.CompletedAt != null && i.CompletedAt >= cutoff)
            .SortByDescending(i => i.CompletedAt)
            .ThenByDescending(i => i.CreatedAt)
            .ToListAsync(ct);
        return items.Select(ToDto).ToList();
    }

    public async Task<int> CleanupCompletedAsync(int olderThanDays, CancellationToken ct = default)
    {
        var cutoff = DateTime.UtcNow.AddDays(-olderThanDays);
        var result = await db.ShoppingItems.DeleteManyAsync(
            i => i.IsCompleted && i.CompletedAt < cutoff, ct);
        return (int)result.DeletedCount;
    }

    private static ShoppingItemDto ToDto(ShoppingItem i) =>
        new(i.Id, i.Name, i.IsCompleted, i.CreatedAt, i.CompletedAt);
}
