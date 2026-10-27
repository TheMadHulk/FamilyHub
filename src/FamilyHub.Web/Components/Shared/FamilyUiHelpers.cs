using System.Globalization;
using System.Text.RegularExpressions;
using FamilyHub.Application;
using FamilyHub.Application.DTOs;
namespace FamilyHub.Web.Components.Shared;

public static class FamilyUiHelpers
{
    private static readonly TimeZoneInfo UkTimeZone = ResolveUkTimeZone();

    private static readonly Dictionary<string, string> MemberColors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Midhun"] = "#4A90D9",
        ["Binta"] = "#9B59B6",
        ["Emmet"] = "#F5A623"
    };

    public static string GetMemberColor(string? name) =>
        name is not null && MemberColors.TryGetValue(name, out var color) ? color : "#607D8B";

    public static string GetEventColor(CalendarEventDto e)
    {
        var member = !string.IsNullOrWhiteSpace(e.FamilyMemberName)
            ? e.FamilyMemberName
            : MemberFromTitle(e.Title);
        if (string.IsNullOrWhiteSpace(member)
            && e.Title.Contains("church", StringComparison.OrdinalIgnoreCase))
            return GetMemberColor("Midhun");

        return GetMemberColor(string.IsNullOrWhiteSpace(member) ? null : member);
    }

    public static string GetInitials(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "?";
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length >= 2
            ? $"{parts[0][0]}{parts[^1][0]}".ToUpperInvariant()
            : name[..Math.Min(2, name.Length)].ToUpperInvariant();
    }

    public static DateTime ToUkLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), UkTimeZone);

    public static DateTime FromUkLocal(DateTime ukLocal) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(ukLocal, DateTimeKind.Unspecified), UkTimeZone);

    public static string ToUkLocalInput(DateTime utc) =>
        ToUkLocal(utc).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture);

    public static string ToUkDateInput(DateTime utc) =>
        ToUkDate(utc).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static DateOnly ToUkDate(DateTime utc) =>
        DateOnly.FromDateTime(ToUkLocal(utc));

    public static DateOnly GetWeekStart(DateOnly date) => FamilyCalendarPeriods.GetWeekStart(date);

    public static IEnumerable<DateOnly> GetWeekDays(DateOnly weekStart) =>
        Enumerable.Range(0, 7).Select(i => weekStart.AddDays(i));

    public static string FormatEventTime(CalendarEventDto evt)
    {
        if (evt.AllDay) return "All day";
        var start = ToUkLocal(evt.StartUtc);
        var end = ToUkLocal(evt.EndUtc);
        return $"{start:h:mm tt} – {end:h:mm tt}";
    }

    public static string FormatEventTimeShort(CalendarEventDto evt)
    {
        if (evt.AllDay) return "All day";
        var start = ToUkLocal(evt.StartUtc);
        var end = ToUkLocal(evt.EndUtc);
        return $"{start:h:mm} – {end:h:mm tt}";
    }

    public static string FormatDayLabel(DateOnly date, DateOnly today)
    {
        if (date == today) return "Today";
        if (date == today.AddDays(1)) return "Tomorrow";
        if (date == today.AddDays(-1)) return "Yesterday";
        return date.ToString("dddd");
    }

    public static string MemberFromTitle(string title)
    {
        var dash = title.IndexOf(" - ", StringComparison.Ordinal);
        return dash > 0 ? title[..dash].Trim() : string.Empty;
    }

    public static IReadOnlyList<CalendarEventDto> DeduplicateEvents(IEnumerable<CalendarEventDto> events) =>
        events
            .GroupBy(GetGlobalEventKey)
            .Select(g => g.First())
            .ToList();

    public static IReadOnlyList<CalendarEventDto> EventsForDay(IEnumerable<CalendarEventDto> events, DateOnly day)
    {
        var dayEvents = events
            .Where(e => OverlapsDay(e, day))
            .GroupBy(e => GetEventDayKey(e, day))
            .Select(g => g.First())
            .ToList();

        dayEvents = ResolveMidhunRoutineConflicts(dayEvents);

        return dayEvents
            .OrderBy(e => e.AllDay ? 0 : 1)
            .ThenBy(e => e.StartUtc)
            .ToList();
    }

    private static string GetGlobalEventKey(CalendarEventDto e)
    {
        var day = FamilyCalendarPeriods.GetEventCalendarDate(e);
        return GetEventDayKey(e, day);
    }

    private static string GetEventDayKey(CalendarEventDto e, DateOnly day)
    {
        var normalized = NormalizeTitle(e.Title);
        var member = (!string.IsNullOrWhiteSpace(e.FamilyMemberName)
            ? e.FamilyMemberName
            : MemberFromTitle(e.Title)).Trim().ToLowerInvariant();
        var label = GetEventLabel(normalized);

        if (e.AllDay)
            return $"allday|{member}|{label}|{day:yyyy-MM-dd}";

        var start = ToUkLocal(e.StartUtc).ToString("HH:mm", CultureInfo.InvariantCulture);
        return $"timed|{member}|{label}|{day:yyyy-MM-dd}|{start}";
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

    private static List<CalendarEventDto> ResolveMidhunRoutineConflicts(List<CalendarEventDto> dayEvents)
    {
        var routines = dayEvents.Where(IsMidhunRoutine).ToList();
        if (routines.Count == 0)
            return dayEvents;

        var holidays = routines.Where(IsHolidayRoutine).ToList();
        if (holidays.Count > 0)
            return dayEvents.Where(e => !IsMidhunRoutine(e) || e.Id == holidays[0].Id).ToList();

        if (routines.Count == 1 && !IsHolidayRoutine(routines[0]))
        {
            var lone = routines[0];
            var label = GetEventLabel(NormalizeTitle(lone.Title));
            var day = ToUkDate(lone.StartUtc);
            if (label == "wfh"
                && !IsBintaWorkingDay(dayEvents)
                && MidhunRoutinePattern.IsDefaultOfficeDay(day.DayOfWeek))
            {
                return dayEvents
                    .Select(e => e.Id == lone.Id ? e with { Title = MidhunRoutinePattern.OfficeTitle } : e)
                    .ToList();
            }
        }

        if (routines.Count <= 1)
            return dayEvents;

        var wfh = routines.FirstOrDefault(r => GetEventLabel(NormalizeTitle(r.Title)) == "wfh");
        var office = routines.FirstOrDefault(r => GetEventLabel(NormalizeTitle(r.Title)) == "office");
        if (wfh is not null && office is not null)
        {
            var day = ToUkDate(wfh.StartUtc);
            var keep = IsBintaWorkingDay(dayEvents)
                ? wfh
                : MidhunRoutinePattern.IsDefaultWfhDay(day.DayOfWeek) ? wfh : office;
            return dayEvents.Where(e => !IsMidhunRoutine(e) || e.Id == keep.Id).ToList();
        }

        return dayEvents;
    }

    private static bool IsMidhunRoutine(CalendarEventDto e)
    {
        if (!e.AllDay)
            return false;

        var member = (!string.IsNullOrWhiteSpace(e.FamilyMemberName)
            ? e.FamilyMemberName
            : MemberFromTitle(e.Title)).Trim();
        if (!member.Equals("Midhun", StringComparison.OrdinalIgnoreCase))
            return false;

        var label = GetEventLabel(NormalizeTitle(e.Title));
        return label is "office" or "wfh" || label.StartsWith("holiday", StringComparison.Ordinal);
    }

    private static bool IsHolidayRoutine(CalendarEventDto e) =>
        GetEventLabel(NormalizeTitle(e.Title)).StartsWith("holiday", StringComparison.Ordinal);

    private static bool IsBintaWorkingDay(IEnumerable<CalendarEventDto> dayEvents) =>
        dayEvents.Any(e =>
        {
            if (!e.AllDay)
                return false;

            var member = (!string.IsNullOrWhiteSpace(e.FamilyMemberName)
                ? e.FamilyMemberName
                : MemberFromTitle(e.Title)).Trim();
            if (!member.Equals("Binta", StringComparison.OrdinalIgnoreCase))
                return false;

            var label = GetEventLabel(NormalizeTitle(e.Title));
            return label.StartsWith("long day", StringComparison.Ordinal);
        });

    public static bool OverlapsDay(CalendarEventDto evt, DateOnly day)
    {
        if (evt.AllDay)
            return FamilyCalendarPeriods.AllDayOverlaps(evt.StartUtc, evt.EndUtc, day);

        var start = ToUkDate(evt.StartUtc);
        var end = ToUkDate(evt.EndUtc <= evt.StartUtc ? evt.StartUtc : evt.EndUtc.AddSeconds(-1));
        return day >= start && day <= end;
    }

    private static TimeZoneInfo ResolveUkTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("GMT Standard Time"); }
        catch { return TimeZoneInfo.Utc; }
    }
}
