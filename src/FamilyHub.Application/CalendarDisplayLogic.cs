using System.Globalization;
using System.Text.RegularExpressions;
using FamilyHub.Application.DTOs;

namespace FamilyHub.Application;

/// <summary>
/// Aligns calendar display with the rota Shifts table: drops stale Binta shift
/// events and fills or corrects Midhun weekday routine events.
/// </summary>
public static class CalendarDisplayLogic
{
    public static IReadOnlyList<CalendarEventDto> Reconcile(
        IReadOnlyList<CalendarEventDto> events,
        IReadOnlySet<DateOnly> bintaWorkingDays,
        DateOnly from,
        DateOnly to,
        string midhunName = "Midhun",
        IReadOnlySet<DateOnly>? bintaNightDays = null)
    {
        var daytimeDays = bintaNightDays is { Count: > 0 }
            ? bintaWorkingDays.Where(d => !bintaNightDays.Contains(d)).ToHashSet()
            : bintaWorkingDays;
        var filtered = events
            .Where(e => !IsStaleBintaShiftEventInternal(e, bintaWorkingDays, from, to))
            .ToList();

        for (var date = from; date <= to; date = date.AddDays(1))
        {
            if (date.DayOfWeek is < DayOfWeek.Monday or > DayOfWeek.Friday)
                continue;

            var expectedTitle = GetExpectedMidhunRoutineTitle(date, daytimeDays);
            var routines = filtered
                .Where(e => IsMidhunRoutineEvent(e, midhunName) && OverlapsUkDay(e, date))
                .ToList();

            if (routines.Any(IsHolidayRoutine))
                continue;

            if (string.IsNullOrEmpty(expectedTitle))
            {
                filtered.RemoveAll(e => routines.Contains(e));
                continue;
            }

            if (routines.Any(r => TitlesMatch(r.Title, expectedTitle)))
                continue;

            filtered.RemoveAll(e => routines.Contains(e));
            filtered.Add(CreateVirtualRoutineEvent(expectedTitle, date, midhunName));
        }

        return filtered;
    }

    public static string? GetExpectedMidhunRoutineTitle(DateOnly date, IReadOnlySet<DateOnly> bintaWorkingDays)
    {
        if (date.DayOfWeek is < DayOfWeek.Monday or > DayOfWeek.Friday)
            return null;

        return bintaWorkingDays.Contains(date)
            ? MidhunRoutinePattern.WfhTitle
            : MidhunRoutinePattern.GetRoutineTitle(date.DayOfWeek);
    }

    public static DateOnly ToUkEventDate(DateTime utc, bool allDay) =>
        allDay
            ? FamilyCalendarPeriods.GetAllDayStartDate(utc)
            : ToUkDate(utc);

    public static DateOnly ToUkEventDate(CalendarEventDto e) =>
        FamilyCalendarPeriods.GetEventCalendarDate(e);

    public static bool IsBintaWorkingShiftTitle(string title)
    {
        var normalized = NormalizeTitle(title);
        if (!normalized.StartsWith("binta - ", StringComparison.Ordinal))
            return false;

        var label = GetEventLabel(normalized);
        return label.StartsWith("long day", StringComparison.Ordinal)
            || label.StartsWith("night", StringComparison.Ordinal);
    }

    public static bool IsStaleBintaShiftEvent(
        CalendarEventDto e,
        IReadOnlySet<DateOnly> bintaWorkingDays,
        DateOnly from,
        DateOnly to) =>
        IsStaleBintaShiftEventInternal(e, bintaWorkingDays, from, to);

    private static bool IsStaleBintaShiftEventInternal(
        CalendarEventDto e,
        IReadOnlySet<DateOnly> bintaWorkingDays,
        DateOnly from,
        DateOnly to)
    {
        if (!IsBintaShiftEvent(e))
            return false;

        var date = ToUkEventDate(e);
        if (date < from || date > to)
            return false;

        return !bintaWorkingDays.Contains(date);
    }

    private static bool IsBintaShiftEvent(CalendarEventDto e)
    {
        if (!e.AllDay)
            return false;

        var member = GetMemberName(e);
        if (!member.Equals("Binta", StringComparison.OrdinalIgnoreCase))
            return false;

        var label = GetEventLabel(NormalizeTitle(e.Title));
        return label.StartsWith("long day", StringComparison.Ordinal)
            || label.StartsWith("night", StringComparison.Ordinal);
    }

    private static bool IsHolidayRoutine(CalendarEventDto e) =>
        GetEventLabel(NormalizeTitle(e.Title)).StartsWith("holiday", StringComparison.Ordinal);

    private static bool IsMidhunRoutineEvent(CalendarEventDto e, string midhunName)
    {
        if (!e.AllDay)
            return false;

        if (!GetMemberName(e).Equals(midhunName, StringComparison.OrdinalIgnoreCase))
            return false;

        var label = GetEventLabel(NormalizeTitle(e.Title));
        return label is "office" or "wfh" || label.StartsWith("holiday", StringComparison.Ordinal);
    }

    private static CalendarEventDto CreateVirtualRoutineEvent(string title, DateOnly date, string midhunName) =>
        new(
            Guid.NewGuid(),
            title,
            null,
            date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            date.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc),
            true,
            "FamilyEvent",
            midhunName,
            DateTime.UtcNow,
            null,
            "Reconciled");

    private static bool TitlesMatch(string actual, string expected) =>
        string.Equals(NormalizeTitle(actual), NormalizeTitle(expected), StringComparison.Ordinal);

    private static bool OverlapsUkDay(CalendarEventDto evt, DateOnly day)
    {
        if (evt.AllDay)
            return FamilyCalendarPeriods.AllDayOverlaps(evt.StartUtc, evt.EndUtc, day);

        var start = ToUkDate(evt.StartUtc);
        var end = ToUkDate(evt.EndUtc <= evt.StartUtc ? evt.StartUtc : evt.EndUtc.AddSeconds(-1));
        return day >= start && day <= end;
    }

    private static DateOnly ToUkDate(DateTime utc) =>
        DateOnly.FromDateTime(FamilyCalendarPeriods.ToUkLocal(utc));

    private static string GetMemberName(CalendarEventDto e)
    {
        if (!string.IsNullOrWhiteSpace(e.FamilyMemberName))
            return e.FamilyMemberName.Trim();

        var dash = e.Title.IndexOf(" - ", StringComparison.Ordinal);
        return dash > 0 ? e.Title[..dash].Trim() : string.Empty;
    }

    private static string GetEventLabel(string normalizedTitle)
    {
        var dash = normalizedTitle.IndexOf(" - ", StringComparison.Ordinal);
        return dash > 0 ? normalizedTitle[(dash + 3)..] : normalizedTitle;
    }

    private static string NormalizeTitle(string title)
    {
        var collapsed = Regex.Replace(title.Trim(), @"\s+", " ");
        return collapsed
            .Replace("LongDay", "Long Day", StringComparison.OrdinalIgnoreCase)
            .ToLowerInvariant();
    }
}
