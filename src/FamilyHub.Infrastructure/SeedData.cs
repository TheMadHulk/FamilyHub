using FamilyHub.Domain.Entities;
using FamilyHub.Infrastructure.Data;
using MongoDB.Driver;

namespace FamilyHub.Infrastructure;

internal static class SeedData
{
    public static async Task SeedAsync(FamilyHubDatabase db, CancellationToken ct = default)
    {
        await db.FamilyMembers.UpdateOneAsync(
            Builders<FamilyMember>.Filter.Eq(m => m.Name, "Arjun"),
            Builders<FamilyMember>.Update.Set(m => m.Name, "Emmet"),
            cancellationToken: ct);

        if (await db.FamilyMembers.CountDocumentsAsync(FilterDefinition<FamilyMember>.Empty, cancellationToken: ct) > 0)
            return;

        var midhun = new FamilyMember { Id = Guid.NewGuid(), Name = "Midhun", Role = Domain.Enums.FamilyMemberRole.Adult };
        var wife = new FamilyMember { Id = Guid.NewGuid(), Name = "Binta", Role = Domain.Enums.FamilyMemberRole.Adult };
        var emmet = new FamilyMember
        {
            Id = Guid.NewGuid(),
            Name = "Emmet",
            Role = Domain.Enums.FamilyMemberRole.Child,
            DateOfBirth = new DateOnly(2018, 3, 15)
        };

        await db.FamilyMembers.InsertManyAsync([midhun, wife, emmet], cancellationToken: ct);

        var weekStart = GetWeekStart(DateOnly.FromDateTime(DateTime.Today));
        var meals = new[]
        {
            new MealPlan { Id = Guid.NewGuid(), WeekStartDate = weekStart, DayOfWeek = DayOfWeek.Monday, MealName = "Chicken Curry" },
            new MealPlan { Id = Guid.NewGuid(), WeekStartDate = weekStart, DayOfWeek = DayOfWeek.Tuesday, MealName = "Pasta" },
            new MealPlan { Id = Guid.NewGuid(), WeekStartDate = weekStart, DayOfWeek = DayOfWeek.Wednesday, MealName = "Pizza" },
            new MealPlan { Id = Guid.NewGuid(), WeekStartDate = weekStart, DayOfWeek = DayOfWeek.Thursday, MealName = "Stir Fry" },
            new MealPlan { Id = Guid.NewGuid(), WeekStartDate = weekStart, DayOfWeek = DayOfWeek.Friday, MealName = "Fish & Chips" },
            new MealPlan { Id = Guid.NewGuid(), WeekStartDate = weekStart, DayOfWeek = DayOfWeek.Saturday, MealName = "Takeaway" },
            new MealPlan { Id = Guid.NewGuid(), WeekStartDate = weekStart, DayOfWeek = DayOfWeek.Sunday, MealName = "Roast Dinner" }
        };
        await db.MealPlans.InsertManyAsync(meals, cancellationToken: ct);

        await db.ShoppingItems.InsertManyAsync(
        [
            new ShoppingItem { Id = Guid.NewGuid(), Name = "Milk" },
            new ShoppingItem { Id = Guid.NewGuid(), Name = "Eggs" },
            new ShoppingItem { Id = Guid.NewGuid(), Name = "Bread" }
        ], cancellationToken: ct);
    }

    private static DateOnly GetWeekStart(DateOnly date)
    {
        var diff = (int)date.DayOfWeek - (int)DayOfWeek.Monday;
        if (diff < 0) diff += 7;
        return date.AddDays(-diff);
    }
}
