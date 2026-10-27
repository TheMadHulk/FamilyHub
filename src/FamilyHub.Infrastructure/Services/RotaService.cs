using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CsvHelper;
using CsvHelper.Configuration;
using ClosedXML.Excel;
using FamilyHub.Application;
using FamilyHub.Application.DTOs;
using FamilyHub.Application.Interfaces;
using FamilyHub.Application.Options;
using FamilyHub.Domain.Entities;
using FamilyHub.Domain.Enums;
using FamilyHub.Infrastructure.Data;
using FamilyHub.Infrastructure.Rota;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace FamilyHub.Infrastructure;

public class RotaService(
    FamilyHubDatabase db,
    IOptions<RotaOptions> rotaOptions,
    IHttpClientFactory httpClientFactory,
    IMemoryCache cache) : IRotaService
{
    private const string MidhunName = "Midhun";
    private const string ChurchTitle = "Church";
    private const string OfficeTitle = MidhunRoutinePattern.OfficeTitle;
    private const string WfhTitle = MidhunRoutinePattern.WfhTitle;
    private const string MidhunHolidayPrefix = MidhunRoutinePattern.HolidayPrefix;
    private const string UkBankHolidayUrl = "https://www.gov.uk/bank-holidays.json";
    private const string UkHolidayCacheKey = "uk-bank-holidays-ew";
    private static readonly TimeZoneInfo UkTimeZone = ResolveUkTimeZone();

    public async Task<int> ImportAsync(Stream fileStream, string fileName, Guid? userId, CancellationToken ct = default)
    {
        var rows = fileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)
            ? ParseExcel(fileStream, fileName)
            : ParseCsv(fileStream);

        var import = new RotaImport
        {
            Id = Guid.NewGuid(),
            FileName = fileName,
            ImportedByUserId = userId
        };
        await db.RotaImports.InsertOneAsync(import, cancellationToken: ct);

        var addedBy = await ResolveUserDisplayNameAsync(userId, ct);

        var defaultMember = await db.FamilyMembers
            .Find(m => m.Name == rotaOptions.Value.DefaultFamilyMemberName)
            .FirstAsync(ct);

        if (rows.Count > 0)
        {
            var dates = rows
                .Select(r => TryParseDate(r.Date, out var parsed) ? parsed : (DateOnly?)null)
                .Where(d => d.HasValue)
                .Select(d => d!.Value)
                .ToList();
            if (dates.Count > 0)
            {
                var from = dates.Min();
                var to = dates.Max();
                var fromUtc = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
                var toUtcExclusive = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
                await db.Shifts.DeleteManyAsync(
                    s => s.FamilyMemberId == defaultMember.Id && s.Date >= from && s.Date <= to, ct);
                await DeleteBintaShiftCalendarEventsAsync(defaultMember.Id, fromUtc, toUtcExclusive, ct);
            }
        }

        var uniqueRows = rows
            .Where(r => !string.IsNullOrWhiteSpace(r.Date) && !string.IsNullOrWhiteSpace(r.Shift))
            .GroupBy(r => new
            {
                Date = r.Date.Trim().ToLowerInvariant(),
                Name = (r.Name ?? rotaOptions.Value.DefaultFamilyMemberName).Trim().ToLowerInvariant()
            })
            .Select(g => g.Last())
            .ToList();

        var allMembers = await db.FamilyMembers.Find(_ => true).ToListAsync(ct);
        var memberByName = allMembers
            .GroupBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var shiftsToInsert = new List<Shift>(uniqueRows.Count);
        var shiftEventsToInsert = new List<CalendarEvent>(uniqueRows.Count);
        foreach (var row in uniqueRows)
        {
            if (!TryParseDate(row.Date, out var date)) continue;
            var shiftType = ResolveShiftType(row);
            var tenToTen = shiftType == ShiftType.LongDay && row.Kind == ApexCellKind.LongDayTenToTen;
            var member = ResolveMember(row.Name, defaultMember, memberByName);
            shiftsToInsert.Add(new Shift
            {
                Id = Guid.NewGuid(),
                FamilyMemberId = member.Id,
                Date = date,
                ShiftType = shiftType,
                CustomLabel = shiftType == ShiftType.Custom ? row.Shift : tenToTen ? ApexRotaParser.LongDayTimeLabel : null,
                SourceImportId = import.Id
            });

            if (shiftType is ShiftType.LongDay or ShiftType.Night)
            {
                var shiftLabel = tenToTen
                    ? $"Long Day ({ApexRotaParser.LongDayTimeLabel})"
                    : FormatShiftTypeLabel(shiftType);
                shiftEventsToInsert.Add(new CalendarEvent
                {
                    Id = Guid.NewGuid(),
                    Title = $"{member.Name} - {shiftLabel}",
                    StartUtc = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                    EndUtc = date.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc),
                    AllDay = true,
                    EventType = CalendarEventType.Shift,
                    FamilyMemberId = member.Id,
                    SyncToGoogle = false,
                    AddedBy = addedBy,
                    Source = CalendarEventSources.FileImport
                });
            }
        }

        if (shiftsToInsert.Count > 0)
            await db.Shifts.InsertManyAsync(shiftsToInsert, cancellationToken: ct);
        if (shiftEventsToInsert.Count > 0)
            await db.CalendarEvents.InsertManyAsync(shiftEventsToInsert, cancellationToken: ct);

        if (rows.Count > 0)
        {
            var parsedDates = rows
                .Select(r => TryParseDate(r.Date, out var parsed) ? parsed : (DateOnly?)null)
                .Where(d => d.HasValue)
                .Select(d => d!.Value)
                .ToList();
            if (parsedDates.Count > 0)
            {
                await SyncFamilyRoutineEventsAsync(
                    defaultMember.Id, parsedDates.Min(), parsedDates.Max(), addedBy, CalendarEventSources.FileImport, ct);
            }
        }

        var count = shiftsToInsert.Count;
        import.ParsedShiftCount = count;
        await db.RotaImports.ReplaceOneAsync(r => r.Id == import.Id, import, cancellationToken: ct);
        return count;
    }

    public async Task<int> ClearImportedShiftsAsync(string? familyMemberName = null, CancellationToken ct = default)
    {
        var targetName = string.IsNullOrWhiteSpace(familyMemberName)
            ? rotaOptions.Value.DefaultFamilyMemberName
            : familyMemberName.Trim();
        var member = await MongoQueries.FindMemberByNameAsync(db, targetName, ct);
        if (member is null) return 0;
        var midhun = await MongoQueries.FindMemberByNameAsync(db, MidhunName, ct);
        var midhunId = midhun?.Id;

        var deleted = await db.Shifts.DeleteManyAsync(s => s.FamilyMemberId == member.Id, ct);
        await db.CalendarEvents.DeleteManyAsync(e =>
            e.EventType == CalendarEventType.Shift && e.FamilyMemberId == member.Id, ct);
        await db.CalendarEvents.DeleteManyAsync(e =>
            e.Title == ChurchTitle
            || e.Title == OfficeTitle
            || e.Title == WfhTitle
            || e.Title.StartsWith(MidhunHolidayPrefix)
            || (midhunId.HasValue && e.FamilyMemberId == midhunId.Value), ct);
        return (int)deleted.DeletedCount;
    }

    public async Task<IReadOnlyList<ShiftDto>> GetShiftsAsync(DateOnly from, DateOnly to, string? familyMemberName = null, CancellationToken ct = default)
    {
        var query = db.Shifts.Find(s => s.Date >= from && s.Date <= to);
        if (!string.IsNullOrWhiteSpace(familyMemberName))
        {
            var member = await MongoQueries.FindMemberByNameAsync(db, familyMemberName, ct);
            if (member is null) return [];
            var shifts = await db.Shifts
                .Find(s => s.FamilyMemberId == member.Id && s.Date >= from && s.Date <= to)
                .SortBy(s => s.Date)
                .ToListAsync(ct);
            return shifts.Select(s => new ShiftDto(
                s.Id, member.Name, s.Date, FormatShiftTypeLabel(s.ShiftType), s.CustomLabel)).ToList();
        }

        var allShifts = await query.SortBy(s => s.Date).ToListAsync(ct);
        var names = await MongoQueries.GetMemberNamesAsync(db, allShifts.Select(s => (Guid?)s.FamilyMemberId), ct);
        return allShifts.Select(s => new ShiftDto(
            s.Id,
            names.GetValueOrDefault(s.FamilyMemberId, "Unknown"),
            s.Date,
            FormatShiftTypeLabel(s.ShiftType),
            s.CustomLabel)).ToList();
    }

    public async Task SyncMidhunRoutineAsync(
        DateOnly from,
        DateOnly to,
        string? addedBy = null,
        string? source = null,
        CancellationToken ct = default)
    {
        var binta = await MongoQueries.FindMemberByNameAsync(db, rotaOptions.Value.DefaultFamilyMemberName, ct);
        if (binta is null) return;
        await SyncFamilyRoutineEventsAsync(binta.Id, from, to, addedBy, source, ct);
    }

    private List<RotaRow> ParseCsv(Stream stream)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var config = new CsvConfiguration(CultureInfo.InvariantCulture) { HasHeaderRecord = true, TrimOptions = TrimOptions.Trim };
        using var csv = new CsvReader(reader, config);
        csv.Read();
        csv.ReadHeader();
        var dateCol = rotaOptions.Value.DateColumn;
        var shiftCol = rotaOptions.Value.ShiftColumn;
        var nameCol = rotaOptions.Value.NameColumn;
        var staffNameMatch = rotaOptions.Value.StaffNameMatch;
        var rows = new List<RotaRow>();
        while (csv.Read())
        {
            var name = nameCol is not null ? csv.GetField(nameCol) : rotaOptions.Value.DefaultFamilyMemberName;
            if (!IsTargetStaff(name, staffNameMatch)) continue;
            var date = csv.GetField(dateCol) ?? "";
            var shift = csv.GetField(shiftCol) ?? "";
            if (string.IsNullOrWhiteSpace(date) || string.IsNullOrWhiteSpace(shift)) continue;
            rows.Add(new RotaRow(date, shift, name));
        }
        return rows;
    }

    private List<RotaRow> ParseExcel(Stream stream, string fileName)
    {
        stream = EnsureSeekable(stream);
        var isApex = IsApexRota(fileName, stream);
        stream.Position = 0;

        if (isApex)
        {
            var apexRows = ApexRotaParser.Parse(stream, fileName, rotaOptions.Value);
            return apexRows.Select(r => new RotaRow(
                r.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                r.RawShift,
                rotaOptions.Value.DefaultFamilyMemberName,
                r.Kind)).ToList();
        }

        return ParseTabularExcel(stream);
    }

    private static Stream EnsureSeekable(Stream stream)
    {
        if (stream.CanSeek) return stream;
        var ms = new MemoryStream();
        stream.CopyTo(ms);
        ms.Position = 0;
        return ms;
    }

    private static bool IsApexRota(string fileName, Stream stream)
    {
        if (fileName.Contains("APEX", StringComparison.OrdinalIgnoreCase)
            || fileName.Contains("ROTA", StringComparison.OrdinalIgnoreCase))
            return true;

        if (!stream.CanSeek) return false;
        var pos = stream.Position;
        try
        {
            using var workbook = new XLWorkbook(stream);
            var sheet = workbook.Worksheets.First();
            var used = sheet.RangeUsed();
            if (used is null) return false;

            for (var col = 2; col <= Math.Min(10, used.LastColumn().ColumnNumber()); col++)
            {
                var header = sheet.Cell(1, col).GetFormattedString().Trim();
                if (ApexRotaParser.TryParseDayMonth(header, out _, out _))
                    return true;
            }
            return false;
        }
        finally
        {
            stream.Position = pos;
        }
    }

    private List<RotaRow> ParseTabularExcel(Stream stream)
    {
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheets.First();
        var headerRow = sheet.FirstRowUsed();
        var headers = headerRow!.CellsUsed().ToDictionary(c => c.GetString(), c => c.Address.ColumnNumber);
        var dateCol = rotaOptions.Value.DateColumn;
        var shiftCol = rotaOptions.Value.ShiftColumn;
        var nameCol = rotaOptions.Value.NameColumn;
        var staffNameMatch = rotaOptions.Value.StaffNameMatch;
        var rows = new List<RotaRow>();
        if (!headers.TryGetValue(dateCol, out var dateIndex) || !headers.TryGetValue(shiftCol, out var shiftIndex))
            return rows;

        var nameIndex = nameCol is not null && headers.ContainsKey(nameCol) ? headers[nameCol] : (int?)null;
        foreach (var row in sheet.RowsUsed().Skip(1))
        {
            var name = nameIndex is int idx ? row.Cell(idx).GetString() : rotaOptions.Value.DefaultFamilyMemberName;
            if (!IsTargetStaff(name, staffNameMatch)) continue;
            var date = row.Cell(dateIndex).GetString();
            var shift = row.Cell(shiftIndex).GetString();
            if (string.IsNullOrWhiteSpace(date) || string.IsNullOrWhiteSpace(shift)) continue;
            rows.Add(new RotaRow(date, shift, name));
        }
        return rows;
    }

    private static FamilyMember ResolveMember(
        string? name,
        FamilyMember defaultMember,
        IReadOnlyDictionary<string, FamilyMember> memberByName)
    {
        if (string.IsNullOrWhiteSpace(name)) return defaultMember;
        return memberByName.TryGetValue(name.Trim(), out var member) ? member : defaultMember;
    }

    private static bool TryParseDate(string value, out DateOnly date)
    {
        if (DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            return true;
        return DateOnly.TryParse(value, new CultureInfo("en-GB"), DateTimeStyles.None, out date);
    }

    public static ShiftType ResolveShiftType(string rawShift, ApexCellKind kind)
    {
        var parsed = ParseShiftType(rawShift);
        if (parsed is ShiftType.Off or ShiftType.AnnualLeave)
            return parsed;

        return kind switch
        {
            ApexCellKind.Night => ShiftType.Night,
            ApexCellKind.LongDayTenToTen => ShiftType.LongDay,
            _ => parsed
        };
    }

    private static ShiftType ResolveShiftType(RotaRow row) => ResolveShiftType(row.Shift, row.Kind);

    public static ShiftType ParseShiftType(string value)
    {
        var normalized = value.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(normalized))
            return ShiftType.Off;

        if (normalized is "0" or "0.0")
            return ShiftType.Off;

        if (Regex.IsMatch(normalized, @"\b(am|pm)\b"))
        {
            return IsNightTimeRange(normalized)
                ? ShiftType.Night
                : ShiftType.LongDay;
        }

        if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out var hours)
            || double.TryParse(normalized, NumberStyles.Float, CultureInfo.GetCultureInfo("en-GB"), out hours))
        {
            return hours switch
            {
                0 => ShiftType.Off,
                >= 11 => ShiftType.LongDay,
                >= 7 => ShiftType.LongDay,
                _ => ShiftType.Custom
            };
        }

        if (Regex.IsMatch(normalized, @"\b(al|annual|leave|holiday)\b"))
            return ShiftType.AnnualLeave;
        if (Regex.IsMatch(normalized, @"\b(ml|mat|maternity)\b"))
            return ShiftType.AnnualLeave;

        return normalized switch
        {
            "long day" or "ld" or "day" or "l" => ShiftType.LongDay,
            "night" or "n" => ShiftType.Night,
            "off" or "rest" or "r" => ShiftType.Off,
            "annual leave" or "al" or "leave" => ShiftType.AnnualLeave,
            _ => ShiftType.Custom
        };
    }

    private static bool IsNightTimeRange(string normalized)
    {
        var matches = Regex.Matches(normalized, @"(\d{1,2})(?::|\.?)(\d{0,2})\s*(am|pm)");
        if (matches.Count < 2) return normalized.Contains("night", StringComparison.OrdinalIgnoreCase);

        static int ToMinutes(Match m)
        {
            var hour = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) % 12;
            var minutes = m.Groups[2].Value.Length == 0 ? 0 : int.Parse(m.Groups[2].Value.PadRight(2, '0'), CultureInfo.InvariantCulture);
            if (m.Groups[3].Value.Equals("pm", StringComparison.OrdinalIgnoreCase)) hour += 12;
            return hour * 60 + minutes;
        }

        var start = ToMinutes(matches[0]);
        var end = ToMinutes(matches[1]);
        return end <= start;
    }

    private static bool IsTargetStaff(string? name, string staffNameMatch) =>
        !string.IsNullOrWhiteSpace(name) && name.Contains(staffNameMatch, StringComparison.OrdinalIgnoreCase);

    private async Task DeleteBintaShiftCalendarEventsAsync(
        Guid bintaId,
        DateTime fromUtc,
        DateTime toUtcExclusive,
        CancellationToken ct)
    {
        var inRange = Builders<CalendarEvent>.Filter.And(
            Builders<CalendarEvent>.Filter.Eq(e => e.FamilyMemberId, bintaId),
            Builders<CalendarEvent>.Filter.Gte(e => e.StartUtc, fromUtc),
            Builders<CalendarEvent>.Filter.Lt(e => e.StartUtc, toUtcExclusive));

        var candidates = await db.CalendarEvents.Find(inRange).ToListAsync(ct);
        var staleIds = candidates
            .Where(e => CalendarDisplayLogic.IsBintaWorkingShiftTitle(e.Title))
            .Select(e => e.Id)
            .ToList();

        if (staleIds.Count > 0)
            await db.CalendarEvents.DeleteManyAsync(e => staleIds.Contains(e.Id), ct);
    }

    private static string FormatShiftTypeLabel(ShiftType shiftType) =>
        shiftType switch
        {
            ShiftType.LongDay => "Long Day",
            ShiftType.AnnualLeave => "Annual Leave",
            _ => shiftType.ToString()
        };

    private async Task SyncFamilyRoutineEventsAsync(
        Guid bintaId,
        DateOnly from,
        DateOnly to,
        string? addedBy,
        string? source,
        CancellationToken ct)
    {
        var midhun = await MongoQueries.FindMemberByNameAsync(db, MidhunName, ct);
        if (midhun is null) return;

        var rangeStart = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var rangeEnd = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        await db.CalendarEvents.DeleteManyAsync(e =>
            e.StartUtc < rangeEnd
            && e.EndUtc > rangeStart
            && (e.Title == OfficeTitle
                || e.Title == WfhTitle
                || e.Title == ChurchTitle
                || e.Title.StartsWith(MidhunHolidayPrefix)), ct);

        var bintaShifts = await db.Shifts
            .Find(s => s.FamilyMemberId == bintaId && s.Date >= from && s.Date <= to)
            .ToListAsync(ct);
        var bintaDaytimeDays = bintaShifts
            .Where(s => s.ShiftType is not (ShiftType.Off or ShiftType.AnnualLeave or ShiftType.Night))
            .Select(s => s.Date)
            .ToHashSet();
        var ukHolidays = await GetUkPublicHolidaysAsync(from, to, ct);
        var midhunLeaveDays = await GetMidhunLeaveDaysAsync(midhun.Id, from, to, ct);

        var routineEvents = new List<CalendarEvent>();
        for (var date = from; date <= to; date = date.AddDays(1))
        {
            if (date.DayOfWeek is >= DayOfWeek.Monday and <= DayOfWeek.Friday)
            {
                string title;
                if (ukHolidays.TryGetValue(date, out var holidayName))
                    title = $"{MidhunHolidayPrefix} ({holidayName})";
                else if (midhunLeaveDays.Contains(date))
                    title = $"{MidhunHolidayPrefix} (Leave)";
                else if (bintaDaytimeDays.Contains(date))
                    title = WfhTitle;
                else
                    title = MidhunRoutinePattern.GetRoutineTitle(date.DayOfWeek);

                if (string.IsNullOrEmpty(title))
                    continue;

                routineEvents.Add(new CalendarEvent
                {
                    Id = Guid.NewGuid(),
                    Title = title,
                    StartUtc = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                    EndUtc = date.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc),
                    AllDay = true,
                    EventType = CalendarEventType.FamilyEvent,
                    FamilyMemberId = midhun.Id,
                    SyncToGoogle = false,
                    AddedBy = addedBy,
                    Source = source
                });
            }

            if (date.DayOfWeek == DayOfWeek.Sunday)
            {
                var churchStartUtc = ToUkUtc(date, new TimeOnly(14, 30));
                var churchEndUtc = ToUkUtc(date, new TimeOnly(17, 0));
                routineEvents.Add(new CalendarEvent
                {
                    Id = Guid.NewGuid(),
                    Title = ChurchTitle,
                    StartUtc = churchStartUtc,
                    EndUtc = churchEndUtc,
                    AllDay = false,
                    EventType = CalendarEventType.FamilyEvent,
                    SyncToGoogle = false,
                    AddedBy = addedBy,
                    Source = source
                });
            }
        }

        if (routineEvents.Count > 0)
            await db.CalendarEvents.InsertManyAsync(routineEvents, cancellationToken: ct);
    }

    private async Task<HashSet<DateOnly>> GetMidhunLeaveDaysAsync(Guid midhunId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var rangeStart = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var rangeEnd = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var leaveEvents = await db.CalendarEvents
            .Find(e => e.FamilyMemberId == midhunId
                && e.EventType == CalendarEventType.Leave
                && e.StartUtc < rangeEnd
                && e.EndUtc > rangeStart)
            .ToListAsync(ct);

        var days = new HashSet<DateOnly>();
        foreach (var leave in leaveEvents)
        {
            var start = DateOnly.FromDateTime(leave.StartUtc);
            var end = DateOnly.FromDateTime(leave.EndUtc <= leave.StartUtc ? leave.StartUtc : leave.EndUtc.AddSeconds(-1));
            for (var date = start; date <= end; date = date.AddDays(1))
            {
                if (date >= from && date <= to)
                    days.Add(date);
            }
        }

        return days;
    }

    private async Task<Dictionary<DateOnly, string>> GetUkPublicHolidaysAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (cache.TryGetValue(UkHolidayCacheKey, out Dictionary<DateOnly, string>? cached) && cached is not null)
            return cached
                .Where(kvp => kvp.Key >= from && kvp.Key <= to)
                .ToDictionary(kvp => kvp.Key, kvp => kvp.Value);

        try
        {
            var client = httpClientFactory.CreateClient();
            using var response = await client.GetAsync(UkBankHolidayUrl, ct);
            if (!response.IsSuccessStatusCode) return [];
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

            if (!document.RootElement.TryGetProperty("england-and-wales", out var ew)
                || !ew.TryGetProperty("events", out var events))
                return [];

            var holidays = new Dictionary<DateOnly, string>();
            foreach (var entry in events.EnumerateArray())
            {
                if (!entry.TryGetProperty("date", out var dateProp)) continue;
                if (!entry.TryGetProperty("title", out var titleProp)) continue;
                if (!DateOnly.TryParse(dateProp.GetString(), out var date)) continue;
                holidays[date] = titleProp.GetString() ?? "Public Holiday";
            }

            cache.Set(UkHolidayCacheKey, holidays, TimeSpan.FromHours(12));
            return holidays
                .Where(kvp => kvp.Key >= from && kvp.Key <= to)
                .ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
        }
        catch
        {
            return [];
        }
    }

    private static DateTime ToUkUtc(DateOnly date, TimeOnly time)
    {
        var local = DateTime.SpecifyKind(date.ToDateTime(time), DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(local, UkTimeZone);
    }

    private static TimeZoneInfo ResolveUkTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("GMT Standard Time"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.Utc; }
        catch (InvalidTimeZoneException) { return TimeZoneInfo.Utc; }
    }

    private async Task<string?> ResolveUserDisplayNameAsync(Guid? userId, CancellationToken ct)
    {
        if (userId is null) return null;

        var user = await db.Users.Find(u => u.Id == userId).FirstOrDefaultAsync(ct);
        if (user is null) return null;

        return !string.IsNullOrWhiteSpace(user.DisplayName)
            ? user.DisplayName
            : !string.IsNullOrWhiteSpace(user.Email)
                ? user.Email
                : null;
    }

    private record RotaRow(string Date, string Shift, string? Name, ApexCellKind Kind = ApexCellKind.Unspecified);
}
