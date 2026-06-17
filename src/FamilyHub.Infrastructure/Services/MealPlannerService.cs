using FamilyHub.Application;
using FamilyHub.Application.DTOs;
using FamilyHub.Application.Interfaces;
using FamilyHub.Domain.Entities;
using FamilyHub.Infrastructure.Data;
using MongoDB.Driver;

namespace FamilyHub.Infrastructure;

public class MealPlannerService(FamilyHubDatabase db) : IMealPlannerService
{
    public async Task<IReadOnlyList<MealPlanDto>> GetWeekAsync(DateOnly? weekStart = null, CancellationToken ct = default)
    {
        var start = weekStart ?? FamilyCalendarPeriods.GetWeekStart(FamilyCalendarPeriods.TodayUk);
        var plans = await db.MealPlans
            .Find(m => m.WeekStartDate == start)
            .SortBy(m => m.DayOfWeek)
            .ToListAsync(ct);
        return plans.Select(p => new MealPlanDto(p.DayOfWeek, p.MealName, p.WeekStartDate)).ToList();
    }

    public async Task<MealPlanDto> SetMealAsync(DayOfWeek day, string mealName, DateOnly? weekStart = null, CancellationToken ct = default)
    {
        var start = weekStart ?? FamilyCalendarPeriods.GetWeekStart(FamilyCalendarPeriods.TodayUk);
        var plan = await db.MealPlans
            .Find(m => m.WeekStartDate == start && m.DayOfWeek == day)
            .FirstOrDefaultAsync(ct);

        if (plan is null)
        {
            plan = new MealPlan
            {
                Id = Guid.NewGuid(),
                WeekStartDate = start,
                DayOfWeek = day,
                MealName = mealName
            };
            await db.MealPlans.InsertOneAsync(plan, cancellationToken: ct);
        }
        else
        {
            plan.MealName = mealName;
            await db.MealPlans.ReplaceOneAsync(m => m.Id == plan.Id, plan, cancellationToken: ct);
        }

        return new MealPlanDto(plan.DayOfWeek, plan.MealName, plan.WeekStartDate);
    }

    public async Task SetWeekAsync(IReadOnlyDictionary<DayOfWeek, string> meals, DateOnly? weekStart = null, CancellationToken ct = default)
    {
        foreach (var (day, meal) in meals)
            await SetMealAsync(day, meal, weekStart, ct);
    }

}
