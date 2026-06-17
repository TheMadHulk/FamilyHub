using System.Globalization;
using FamilyHub.Application.DTOs;

namespace FamilyHub.Application;

/// <summary>
/// UK calendar week/month boundaries used by the dashboard, meal planner, and AI assistant.
/// Weeks run Monday–Sunday; months are standard calendar months in UK local date.
/// </summary>
public static class FamilyCalendarPeriods
{
    private static readonly TimeZoneInfo UkTimeZone = ResolveUkTimeZone();

    public static DateOnly TodayUk =>
        DateOnly.FromDateTime(ToUkLocal(DateTime.UtcNow));

    public static DateOnly GetWeekStart(DateOnly date)
    {
        var diff = (int)date.DayOfWeek - (int)DayOfWeek.Monday;
        if (diff < 0) diff += 7;
        return date.AddDays(-diff);
    }

    public sealed record DatePeriod(string Name, DateOnly Start, DateOnly EndInclusive)
    {
        public string RangeLabel => $"{Start:yyyy-MM-dd} to {EndInclusive:yyyy-MM-dd}";
    }

    public static DatePeriod ThisWeek()
    {
        var start = GetWeekStart(TodayUk);
        return new DatePeriod("this_week", start, start.AddDays(6));
    }

    public static DatePeriod NextWeek()
    {
        var start = GetWeekStart(TodayUk).AddDays(7);
        return new DatePeriod("next_week", start, start.AddDays(6));
    }

    public static DatePeriod ThisMonth()
    {
        var today = TodayUk;
        var start = new DateOnly(today.Year, today.Month, 1);
        return new DatePeriod("this_month", start, start.AddMonths(1).AddDays(-1));
    }

    public static DatePeriod NextMonth()
    {
        var start = new DateOnly(TodayUk.Year, TodayUk.Month, 1).AddMonths(1);
        return new DatePeriod("next_month", start, start.AddMonths(1).AddDays(-1));
    }

    public static bool TryResolve(string? periodName, out DatePeriod period)
    {
        period = default!;
        if (string.IsNullOrWhiteSpace(periodName))
            return false;

        var resolved = periodName.Trim().ToLowerInvariant() switch
        {
            "this_week" or "this week" => ThisWeek(),
            "next_week" or "next week" => NextWeek(),
            "this_month" or "this month" => ThisMonth(),
            "next_month" or "next month" => NextMonth(),
            _ => (DatePeriod?)null
        };

        if (resolved is null)
            return false;

        period = resolved;
        return true;
    }

    /// <summary>
    /// Converts an inclusive date range to the UTC query bounds used by <see cref="Interfaces.ICalendarService"/>.
    /// </summary>
    public static (DateTime FromUtc, DateTime ToUtc) ToQueryRange(DatePeriod period)
    {
        var from = period.Start.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var to = period.EndInclusive.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        return (from, to);
    }

    public static string BuildAiContextBlock()
    {
        var today = TodayUk;
        var thisWeek = ThisWeek();
        var nextWeek = NextWeek();
        var thisMonth = ThisMonth();
        var nextMonth = NextMonth();

        return $"""
            Calendar conventions (UK / Europe/London — same as the Family Hub UI):
            - Today: {today:yyyy-MM-dd} ({today:dddd})
            - This week (Mon–Sun): {thisWeek.RangeLabel}
            - Next week (Mon–Sun): {nextWeek.RangeLabel}
            - This month ({thisMonth.Start:MMMM yyyy}): {thisMonth.RangeLabel}
            - Next month ({nextMonth.Start:MMMM yyyy}): {nextMonth.RangeLabel}
            When the user says "this week", "next week", "this month", or "next month", use those exact ranges.
            For GetCalendarEvents, pass the period name (this_week, next_week, this_month, next_month) instead of guessing dates.
            """;
    }

    public static DateTime ToUkLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), UkTimeZone);

    /// <summary>
    /// All-day events are stored on UTC date boundaries. During BST, converting end-of-day
    /// UTC to UK local can spill onto the next calendar date — use UTC dates for overlap checks.
    /// </summary>
    public static DateOnly GetAllDayStartDate(DateTime startUtc) =>
        DateOnly.FromDateTime(DateTime.SpecifyKind(startUtc, DateTimeKind.Utc));

    public static DateOnly GetAllDayEndDate(DateTime startUtc, DateTime endUtc)
    {
        var endInstant = endUtc <= startUtc ? startUtc : endUtc.AddSeconds(-1);
        return DateOnly.FromDateTime(DateTime.SpecifyKind(endInstant, DateTimeKind.Utc));
    }

    public static bool AllDayOverlaps(DateTime startUtc, DateTime endUtc, DateOnly day)
    {
        var start = GetAllDayStartDate(startUtc);
        var end = GetAllDayEndDate(startUtc, endUtc);
        return day >= start && day <= end;
    }

    public static DateOnly GetEventCalendarDate(CalendarEventDto e) =>
        e.AllDay
            ? GetAllDayStartDate(e.StartUtc)
            : DateOnly.FromDateTime(ToUkLocal(e.StartUtc));

    private static TimeZoneInfo ResolveUkTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("GMT Standard Time"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.Utc; }
        catch (InvalidTimeZoneException) { return TimeZoneInfo.Utc; }
    }
}
