using FamilyHub.Application;
using FamilyHub.Application.DTOs;
using FamilyHub.Application.Interfaces;
using FamilyHub.Domain.Entities;using FamilyHub.Domain.Enums;
using FamilyHub.Infrastructure.Data;
using MongoDB.Driver;

namespace FamilyHub.Infrastructure;

public class CalendarService(FamilyHubDatabase db, IRotaService rotaService) : ICalendarService
{
    private static readonly HashSet<CalendarEventType> SyncableTypes =
    [
        CalendarEventType.Appointment,
        CalendarEventType.Leave,
        CalendarEventType.Birthday,
        CalendarEventType.Anniversary,
        CalendarEventType.Holiday,
        CalendarEventType.SchoolActivity,
        CalendarEventType.MedicalAppointment
    ];

    public async Task<CalendarEventDto> CreateAsync(CreateCalendarEventRequest request, CancellationToken ct = default)
    {
        var eventType = Enum.Parse<CalendarEventType>(request.EventType, ignoreCase: true);
        var member = string.IsNullOrWhiteSpace(request.FamilyMemberName)
            ? null
            : await MongoQueries.FindMemberByNameAsync(db, request.FamilyMemberName, ct);

        var entity = new CalendarEvent
        {
            Id = Guid.NewGuid(),
            Title = request.Title,
            Description = request.Description,
            StartUtc = request.StartUtc,
            EndUtc = request.EndUtc,
            AllDay = request.AllDay,
            EventType = eventType,
            FamilyMemberId = member?.Id,
            SyncToGoogle = SyncableTypes.Contains(eventType),
            AddedBy = request.AddedBy,
            Source = request.Source
        };

        await db.CalendarEvents.InsertOneAsync(entity, cancellationToken: ct);
        if (eventType == CalendarEventType.Leave && member is not null)
        {
            await RemoveShiftsForLeaveAsync(member.Id, request.StartUtc, request.EndUtc, ct);
            if (member.Name.Equals("Binta", StringComparison.OrdinalIgnoreCase))
            {
                var from = DateOnly.FromDateTime(request.StartUtc);
                var to = DateOnly.FromDateTime(request.EndUtc <= request.StartUtc
                    ? request.StartUtc
                    : request.EndUtc.AddSeconds(-1));
                await rotaService.SyncMidhunRoutineAsync(from, to, request.AddedBy, request.Source, ct);
            }
        }
        return ToDto(entity, member?.Name);    }

    public async Task<CalendarEventDto?> UpdateAsync(UpdateCalendarEventRequest request, CancellationToken ct = default)
    {
        var entity = await db.CalendarEvents.Find(e => e.Id == request.Id).FirstOrDefaultAsync(ct);
        if (entity is null) return null;

        if (request.Title is not null) entity.Title = request.Title;
        if (request.Description is not null) entity.Description = request.Description;
        if (request.StartUtc.HasValue) entity.StartUtc = request.StartUtc.Value;
        if (request.EndUtc.HasValue) entity.EndUtc = request.EndUtc.Value;
        if (request.AllDay.HasValue) entity.AllDay = request.AllDay.Value;
        if (request.EventType is not null)
        {
            entity.EventType = Enum.Parse<CalendarEventType>(request.EventType, ignoreCase: true);
            entity.SyncToGoogle = SyncableTypes.Contains(entity.EventType);
        }
        if (request.FamilyMemberName is not null)
        {
            var member = await MongoQueries.FindMemberByNameAsync(db, request.FamilyMemberName, ct);
            entity.FamilyMemberId = member?.Id;
        }

        entity.Source = CalendarEventSources.Ui;

        await db.CalendarEvents.ReplaceOneAsync(e => e.Id == entity.Id, entity, cancellationToken: ct);
        var memberName = await MongoQueries.GetMemberNameAsync(db, entity.FamilyMemberId, ct);
        return ToDto(entity, memberName);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var result = await db.CalendarEvents.DeleteOneAsync(e => e.Id == id, ct);
        return result.DeletedCount > 0;
    }

    public async Task<IReadOnlyList<CalendarEventDto>> GetEventsAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
    {
        var (from, to) = ToUkInclusiveRange(fromUtc, toUtc);
        var alignment = await EnsureRotaAlignedAsync(from, to, ct);

        var events = await db.CalendarEvents
            .Find(e => e.StartUtc < toUtc && e.EndUtc > fromUtc)
            .SortBy(e => e.StartUtc)
            .ToListAsync(ct);
        var names = await MongoQueries.GetMemberNamesAsync(db, events.Select(e => e.FamilyMemberId), ct);
        var dtos = events.Select(e => ToDto(e, e.FamilyMemberId is Guid id && names.TryGetValue(id, out var n) ? n : null)).ToList();

        return alignment is null
            ? dtos
            : CalendarDisplayLogic.Reconcile(dtos, alignment.WorkingDays, from, to, bintaNightDays: alignment.NightDays);
    }

    private async Task<RotaAlignment?> EnsureRotaAlignedAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var binta = await MongoQueries.FindMemberByNameAsync(db, "Binta", ct);
        if (binta is null)
            return null;

        var shifts = await db.Shifts
            .Find(s => s.FamilyMemberId == binta.Id && s.Date >= from && s.Date <= to)
            .ToListAsync(ct);
        var bintaWorkingDays = shifts
            .Where(s => s.ShiftType != ShiftType.Off && s.ShiftType != ShiftType.AnnualLeave)
            .Select(s => s.Date)
            .ToHashSet();
        var bintaNightDays = shifts
            .Where(s => s.ShiftType == ShiftType.Night)
            .Select(s => s.Date)
            .ToHashSet();

        var rangeStart = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var rangeEnd = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var bintaEvents = await db.CalendarEvents
            .Find(e => e.FamilyMemberId == binta.Id
                && e.AllDay
                && e.StartUtc < rangeEnd
                && e.EndUtc > rangeStart)
            .ToListAsync(ct);

        var staleIds = bintaEvents
            .Where(e => CalendarDisplayLogic.IsBintaWorkingShiftTitle(e.Title))
            .Where(e =>
            {
                var date = FamilyCalendarPeriods.GetAllDayStartDate(e.StartUtc);
                return date >= from && date <= to && !bintaWorkingDays.Contains(date);
            })
            .Select(e => e.Id)
            .ToList();

        if (staleIds.Count > 0)
            await db.CalendarEvents.DeleteManyAsync(e => staleIds.Contains(e.Id), ct);

        await rotaService.SyncMidhunRoutineAsync(from, to, null, CalendarEventSources.Reconcile, ct);
        return new RotaAlignment(bintaWorkingDays, bintaNightDays);
    }

    private sealed record RotaAlignment(HashSet<DateOnly> WorkingDays, HashSet<DateOnly> NightDays);

    private static (DateOnly From, DateOnly ToInclusive) ToUkInclusiveRange(DateTime fromUtc, DateTime toUtc)
    {
        var from = DateOnly.FromDateTime(FamilyCalendarPeriods.ToUkLocal(fromUtc));
        var lastInstant = toUtc > fromUtc ? toUtc.AddTicks(-1) : toUtc;
        var to = DateOnly.FromDateTime(FamilyCalendarPeriods.ToUkLocal(lastInstant));
        return (from, to);
    }

    public async Task<IReadOnlyList<CalendarEventDto>> GetTodayAsync(CancellationToken ct = default)
    {
        var today = DateTime.UtcNow.Date;
        return await GetEventsAsync(today, today.AddDays(1), ct);
    }

    public async Task<IReadOnlyList<CalendarEventDto>> GetUpcomingAsync(int days = 7, CancellationToken ct = default)
    {
        var from = DateTime.UtcNow;
        return await GetEventsAsync(from, from.AddDays(days), ct);
    }

    public async Task<IReadOnlyList<FreeWeekendDto>> FindFreeWeekendsAsync(int weeksAhead = 8, CancellationToken ct = default)
    {
        var from = DateOnly.FromDateTime(DateTime.Today);
        var to = from.AddDays(weeksAhead * 7);
        var events = await db.CalendarEvents
            .Find(e => e.StartUtc <= to.ToDateTime(TimeOnly.MaxValue) && e.EndUtc >= from.ToDateTime(TimeOnly.MinValue))
            .ToListAsync(ct);

        var busyDates = events
            .SelectMany(e =>
            {
                var start = DateOnly.FromDateTime(e.StartUtc);
                var end = DateOnly.FromDateTime(e.EndUtc);
                return Enumerable.Range(0, end.DayNumber - start.DayNumber + 1)
                    .Select(i => start.AddDays(i));
            })
            .ToHashSet();

        var results = new List<FreeWeekendDto>();
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            if (d.DayOfWeek != DayOfWeek.Saturday) continue;
            var sunday = d.AddDays(1);
            if (!busyDates.Contains(d) && !busyDates.Contains(sunday))
                results.Add(new FreeWeekendDto(d, sunday, "No calendar events scheduled"));
        }
        return results;
    }

    private static CalendarEventDto ToDto(CalendarEvent e, string? memberName) =>
        new(e.Id, e.Title, e.Description, e.StartUtc, e.EndUtc, e.AllDay,
            e.EventType.ToString(), memberName, e.CreatedAt, e.AddedBy, e.Source);

    private async Task RemoveShiftsForLeaveAsync(Guid familyMemberId, DateTime startUtc, DateTime endUtc, CancellationToken ct)
    {
        var from = DateOnly.FromDateTime(startUtc);
        var to = DateOnly.FromDateTime(endUtc <= startUtc ? startUtc : endUtc.AddSeconds(-1));

        await db.Shifts.DeleteManyAsync(
            s => s.FamilyMemberId == familyMemberId && s.Date >= from && s.Date <= to, ct);
        await db.CalendarEvents.DeleteManyAsync(
            e => e.EventType == CalendarEventType.Shift
                && e.FamilyMemberId == familyMemberId
                && e.StartUtc < endUtc
                && e.EndUtc > startUtc, ct);
    }
}
