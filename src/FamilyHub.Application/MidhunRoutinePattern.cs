namespace FamilyHub.Application;

/// <summary>
/// Midhun's default weekday routine when Binta is not working.
/// Mon/Wed/Fri: half day in office. Tue/Thu: WFH.
/// </summary>
public static class MidhunRoutinePattern
{
    public const string OfficeTitle = "Midhun - Office";
    public const string WfhTitle = "Midhun - WFH";
    public const string HolidayPrefix = "Midhun - Holiday";

    public static bool IsDefaultOfficeDay(DayOfWeek day) =>
        day is DayOfWeek.Monday or DayOfWeek.Wednesday or DayOfWeek.Friday;

    public static bool IsDefaultWfhDay(DayOfWeek day) =>
        day is DayOfWeek.Tuesday or DayOfWeek.Thursday;

    public static string GetRoutineTitle(DayOfWeek day) =>
        IsDefaultWfhDay(day) ? WfhTitle : IsDefaultOfficeDay(day) ? OfficeTitle : string.Empty;

    public static string BuildAiContextBlock() =>
        """
        Midhun weekday routine when Binta is off (default if not specified):
        - Monday, Wednesday, Friday: half day in office (Midhun - Office)
        - Tuesday, Thursday: work from home (Midhun - WFH)
        When Binta is working a daytime shift (including an orange 10:00-22:00 long day), Midhun is WFH to cover childcare.
        When Binta is on a night shift (sky blue on the rota), Midhun keeps his default weekday pattern and can go to the office.
        When booking leave or holiday for Binta, ask whether Midhun is also off those days.
        If the user does not say Midhun is off, apply his default weekday pattern above (do not mark him off).
        If the user confirms Midhun is off too, set midhunAlsoOff to true on CreateCalendarEvent.
        """;
}
