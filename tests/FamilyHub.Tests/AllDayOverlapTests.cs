using FamilyHub.Application;

namespace FamilyHub.Tests;

public class AllDayOverlapTests
{
    [Fact]
    public void AllDayOverlaps_DoesNotSpillOntoNextUkDay_DuringBst()
    {
        var startUtc = new DateOnly(2026, 6, 16).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var endUtc = new DateOnly(2026, 6, 16).ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);

        Assert.True(FamilyCalendarPeriods.AllDayOverlaps(startUtc, endUtc, new DateOnly(2026, 6, 16)));
        Assert.False(FamilyCalendarPeriods.AllDayOverlaps(startUtc, endUtc, new DateOnly(2026, 6, 17)));
    }
}
