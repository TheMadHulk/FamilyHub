using FamilyHub.Application;

namespace FamilyHub.Tests;

public class MidhunRoutinePatternTests
{
    [Theory]
    [InlineData(DayOfWeek.Monday, MidhunRoutinePattern.OfficeTitle)]
    [InlineData(DayOfWeek.Tuesday, MidhunRoutinePattern.WfhTitle)]
    [InlineData(DayOfWeek.Wednesday, MidhunRoutinePattern.OfficeTitle)]
    [InlineData(DayOfWeek.Thursday, MidhunRoutinePattern.WfhTitle)]
    [InlineData(DayOfWeek.Friday, MidhunRoutinePattern.OfficeTitle)]
    public void GetRoutineTitle_ReturnsDefaultWeekdayPattern(DayOfWeek day, string expected)
    {
        Assert.Equal(expected, MidhunRoutinePattern.GetRoutineTitle(day));
    }

    [Theory]
    [InlineData(DayOfWeek.Saturday)]
    [InlineData(DayOfWeek.Sunday)]
    public void GetRoutineTitle_ReturnsEmptyForWeekend(DayOfWeek day)
    {
        Assert.Equal(string.Empty, MidhunRoutinePattern.GetRoutineTitle(day));
    }
}
