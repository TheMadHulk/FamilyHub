namespace FamilyHub.Domain.Entities;

public class MealPlan
{
    public Guid Id { get; set; }
    public DateOnly WeekStartDate { get; set; }
    public DayOfWeek DayOfWeek { get; set; }
    public string MealName { get; set; } = string.Empty;
}
