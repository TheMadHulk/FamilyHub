using FamilyHub.Application;
using FamilyHub.Application.DTOs;

namespace FamilyHub.Tests;

public class CalendarDisplayLogicTests
{
    private static readonly DateOnly Wednesday = new(2026, 6, 17);

    [Fact]
    public void Reconcile_RemovesStaleBintaShift_WhenRotaSaysOff()
    {
        var staleShift = CreateEvent("Binta - Long Day", Wednesday, "Binta");
        var midhunWfh = CreateEvent(MidhunRoutinePattern.WfhTitle, Wednesday, "Midhun");

        var result = CalendarDisplayLogic.Reconcile(
            [staleShift, midhunWfh],
            bintaWorkingDays: new HashSet<DateOnly>(),
            Wednesday,
            Wednesday);

        Assert.DoesNotContain(result, e => e.Title.Contains("Binta", StringComparison.Ordinal));
        Assert.Contains(result, e => e.Title == MidhunRoutinePattern.OfficeTitle);
    }

    [Fact]
    public void Reconcile_KeepsBintaShift_WhenRotaSaysWorking()
    {
        var shift = CreateEvent("Binta - Long Day", Wednesday, "Binta");
        var workingDays = new HashSet<DateOnly> { Wednesday };

        var result = CalendarDisplayLogic.Reconcile(
            [shift],
            workingDays,
            Wednesday,
            Wednesday);

        Assert.Contains(result, e => e.Title == "Binta - Long Day");
    }

    [Fact]
    public void Reconcile_AddsMidhunOffice_WhenBintaOffOnWednesday()
    {
        var result = CalendarDisplayLogic.Reconcile(
            [],
            bintaWorkingDays: new HashSet<DateOnly>(),
            Wednesday,
            Wednesday);

        Assert.Single(result);
        Assert.Equal(MidhunRoutinePattern.OfficeTitle, result[0].Title);
    }

    [Fact]
    public void Reconcile_ReplacesStaleMidhunWfh_WithOffice_WhenBintaOffOnWednesday()
    {
        var staleWfh = CreateEvent(MidhunRoutinePattern.WfhTitle, Wednesday, "Midhun");

        var result = CalendarDisplayLogic.Reconcile(
            [staleWfh],
            bintaWorkingDays: new HashSet<DateOnly>(),
            Wednesday,
            Wednesday);

        Assert.Single(result);
        Assert.Equal(MidhunRoutinePattern.OfficeTitle, result[0].Title);
    }

    [Fact]
    public void Reconcile_UsesWfh_WhenBintaWorking()
    {
        var shift = CreateEvent("Binta - Long Day", Wednesday, "Binta");
        var workingDays = new HashSet<DateOnly> { Wednesday };

        var result = CalendarDisplayLogic.Reconcile(
            [shift],
            workingDays,
            Wednesday,
            Wednesday);

        Assert.Equal(2, result.Count);
        Assert.Contains(result, e => e.Title == MidhunRoutinePattern.WfhTitle);
    }

    [Fact]
    public void Reconcile_UsesOffice_WhenBintaIsOnNight()
    {
        var night = CreateEvent("Binta - Night", Wednesday, "Binta");
        var workingDays = new HashSet<DateOnly> { Wednesday };
        var nightDays = new HashSet<DateOnly> { Wednesday };

        var result = CalendarDisplayLogic.Reconcile(
            [night],
            workingDays,
            Wednesday,
            Wednesday,
            bintaNightDays: nightDays);

        Assert.Contains(result, e => e.Title == "Binta - Night");
        Assert.Contains(result, e => e.Title == MidhunRoutinePattern.OfficeTitle);
        Assert.DoesNotContain(result, e => e.Title == MidhunRoutinePattern.WfhTitle);
    }

    [Fact]
    public void Reconcile_KeepsTimedLongDay_AndUsesWfh()
    {
        var shift = CreateEvent("Binta - Long Day (10:00-22:00)", Wednesday, "Binta");
        var workingDays = new HashSet<DateOnly> { Wednesday };

        var result = CalendarDisplayLogic.Reconcile(
            [shift],
            workingDays,
            Wednesday,
            Wednesday);

        Assert.Contains(result, e => e.Title == "Binta - Long Day (10:00-22:00)");
        Assert.Contains(result, e => e.Title == MidhunRoutinePattern.WfhTitle);
    }

    [Fact]
    public void Reconcile_LeavesHolidayRoutineUntouched()
    {
        var holiday = CreateEvent("Midhun - Holiday (Leave)", Wednesday, "Midhun");

        var result = CalendarDisplayLogic.Reconcile(
            [holiday],
            bintaWorkingDays: new HashSet<DateOnly>(),
            Wednesday,
            Wednesday);

        Assert.Single(result);
        Assert.Equal(holiday.Title, result[0].Title);
    }

    private static CalendarEventDto CreateEvent(string title, DateOnly date, string member) =>
        new(
            Guid.NewGuid(),
            title,
            null,
            date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            date.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc),
            true,
            "FamilyEvent",
            member,
            DateTime.UtcNow,
            null,
            "Test");
}
