using FamilyHub.Application.DTOs;
using FamilyHub.Application.Interfaces;
using FamilyHub.Domain.Enums;
using FamilyHub.Infrastructure.Data;
using MongoDB.Driver;

namespace FamilyHub.Infrastructure;

public class SchedulingQueryService(FamilyHubDatabase db) : ISchedulingQueryService
{
    public async Task<IReadOnlyList<FreeWeekendDto>> FindMutualFreeWeekendsAsync(int weeksAhead = 8, bool ignoreChurchEvents = false, CancellationToken ct = default)
    {
        var from = DateOnly.FromDateTime(DateTime.Today);
        var to = from.AddDays(weeksAhead * 7);

        var wife = await MongoQueries.FindMemberByNameAsync(db, "Binta", ct);
        if (wife is null)
            return [];

        var wifeBusy = await GetBusyDatesAsync(wife.Id, from, to, ct);
        var calendarBusy = await GetCalendarBusyDatesAsync(from, to, ignoreChurchEvents, ct);

        var results = new List<FreeWeekendDto>();
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            if (d.DayOfWeek != DayOfWeek.Saturday) continue;
            var sunday = d.AddDays(1);
            var wifeOff = !wifeBusy.Contains(d) && !wifeBusy.Contains(sunday);
            var familyFree = !calendarBusy.Contains(d) && !calendarBusy.Contains(sunday);
            if (wifeOff && familyFree)
                results.Add(new FreeWeekendDto(d, sunday, "Both partners free — no shifts or events"));
        }
        return results;
    }

    public async Task<IReadOnlyList<FreeTimeSlotDto>> FindFreeEveningsAsync(int daysAhead = 14, CancellationToken ct = default)
    {
        var from = DateOnly.FromDateTime(DateTime.Today);
        var to = from.AddDays(daysAhead);
        var events = await db.CalendarEvents
            .Find(e => e.StartUtc <= to.ToDateTime(TimeOnly.MaxValue))
            .ToListAsync(ct);

        var results = new List<FreeTimeSlotDto>();
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            var eveningStart = d.ToDateTime(new TimeOnly(17, 0), DateTimeKind.Utc);
            var eveningEnd = d.ToDateTime(new TimeOnly(21, 0), DateTimeKind.Utc);
            var hasConflict = events.Any(e => e.StartUtc < eveningEnd && e.EndUtc > eveningStart);
            if (!hasConflict)
                results.Add(new FreeTimeSlotDto(d, "Evening (5pm-9pm)", "No scheduled events"));
        }
        return results;
    }

    public async Task<int> CountAnnualLeaveDaysAsync(string familyMemberName, int year, CancellationToken ct = default)
    {
        var member = await MongoQueries.FindMemberByNameAsync(db, familyMemberName, ct);
        if (member is null) return 0;

        return (int)await db.Shifts.CountDocumentsAsync(s =>
            s.FamilyMemberId == member.Id
            && s.ShiftType == ShiftType.AnnualLeave
            && s.Date.Year == year, cancellationToken: ct);
    }

    private async Task<HashSet<DateOnly>> GetBusyDatesAsync(Guid memberId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var shifts = await db.Shifts
            .Find(s => s.FamilyMemberId == memberId && s.Date >= from && s.Date <= to
                && s.ShiftType != ShiftType.Off && s.ShiftType != ShiftType.AnnualLeave)
            .ToListAsync(ct);
        return shifts.Select(s => s.Date).ToHashSet();
    }

    private async Task<HashSet<DateOnly>> GetCalendarBusyDatesAsync(DateOnly from, DateOnly to, bool ignoreChurchEvents, CancellationToken ct)
    {
        var events = await db.CalendarEvents
            .Find(e => e.StartUtc <= to.ToDateTime(TimeOnly.MaxValue) && e.EndUtc >= from.ToDateTime(TimeOnly.MinValue))
            .ToListAsync(ct);

        if (ignoreChurchEvents)
            events = events
                .Where(e => !e.Title.Contains("church", StringComparison.OrdinalIgnoreCase))
                .ToList();

        return events.SelectMany(e =>
        {
            var start = DateOnly.FromDateTime(e.StartUtc);
            var end = DateOnly.FromDateTime(e.EndUtc);
            return Enumerable.Range(0, end.DayNumber - start.DayNumber + 1).Select(i => start.AddDays(i));
        }).ToHashSet();
    }
}
