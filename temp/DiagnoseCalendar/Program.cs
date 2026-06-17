using FamilyHub.Application;
using FamilyHub.Application.DTOs;
using FamilyHub.Application.Options;
using FamilyHub.Domain.Enums;
using FamilyHub.Infrastructure;
using FamilyHub.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;

BsonSerializer.RegisterSerializer(new GuidSerializer(GuidRepresentation.Standard));

var settingsPath = Path.Combine(
    AppContext.BaseDirectory, "..", "..", "..", "..", "src", "FamilyHub.Web", "appsettings.Development.json");
if (!File.Exists(settingsPath))
    settingsPath = @"C:\Users\madhu\Fam Dash\src\FamilyHub.Web\appsettings.Development.json";

var json = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(settingsPath));
var conn = json.RootElement.GetProperty("MongoDB").GetProperty("ConnectionString").GetString()!;
var dbName = json.RootElement.GetProperty("MongoDB").GetProperty("DatabaseName").GetString()!;

var client = new MongoClient(conn);
var db = new FamilyHubDatabase(client.GetDatabase(dbName));
var rota = new RotaService(
    db,
    Options.Create(new RotaOptions()),
    new HttpClientFactory(),
    new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()));
var calendar = new CalendarService(db, rota);

var jun17 = new DateOnly(2026, 6, 17);
var weekStart = FamilyCalendarPeriods.GetWeekStart(jun17);
var fromUtc = weekStart.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
var toUtc = weekStart.AddDays(7).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

Console.WriteLine("=== BEFORE ===");
await DumpDayAsync(db, jun17);

var rotaPath = @"C:\Users\madhu\Fam Dash\temp\rota-copy.xlsx";
if (!File.Exists(rotaPath))
    rotaPath = @"c:\Users\madhu\Downloads\APEX ROTA Sept 2025-Dec 2026 Version 2 - Updated Apr 26-1.xlsx";

if (File.Exists(rotaPath))
{
    Console.WriteLine($"\n=== IMPORTING {Path.GetFileName(rotaPath)} ===");
    await using var stream = File.OpenRead(rotaPath);
    var count = await rota.ImportAsync(stream, Path.GetFileName(rotaPath), null);
    Console.WriteLine($"Imported {count} shifts");
}

Console.WriteLine("\n=== AFTER IMPORT ===");
await DumpDayAsync(db, jun17);

Console.WriteLine("\n=== CALENDAR SERVICE (week view) ===");
var events = await calendar.GetEventsAsync(fromUtc, toUtc);
var dayEvents = events.Where(e => FamilyCalendarPeriods.AllDayOverlaps(e.StartUtc, e.EndUtc, jun17) 
    || (!e.AllDay && CalendarDisplayLogic.ToUkEventDate(e) == jun17)).ToList();
foreach (var e in dayEvents)
    Console.WriteLine($"  {e.Title} | member={e.FamilyMemberName} | source={e.Source}");

static async Task DumpDayAsync(FamilyHubDatabase db, DateOnly day)
{
    var members = await db.FamilyMembers.Find(_ => true).ToListAsync();
    var binta = members.FirstOrDefault(m => m.Name.Equals("Binta", StringComparison.OrdinalIgnoreCase));
    var midhun = members.FirstOrDefault(m => m.Name.Equals("Midhun", StringComparison.OrdinalIgnoreCase));
    Console.WriteLine($"Binta member: {binta?.Name ?? "MISSING"} id={binta?.Id}");
    Console.WriteLine($"Midhun member: {midhun?.Name ?? "MISSING"} id={midhun?.Id}");

    if (binta is not null)
    {
        var shift = await db.Shifts.Find(s => s.FamilyMemberId == binta.Id && s.Date == day).FirstOrDefaultAsync();
        Console.WriteLine($"Shift: {shift?.ShiftType.ToString() ?? "NO ROW"}");
    }

    var startUtc = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
    var endUtc = day.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
    var cal = await db.CalendarEvents
        .Find(e => e.StartUtc < endUtc && e.EndUtc > startUtc)
        .ToListAsync();
    foreach (var e in cal)
        Console.WriteLine($"  Event: {e.Title} type={e.EventType} memberId={e.FamilyMemberId} source={e.Source}");
    if (cal.Count == 0)
        Console.WriteLine("  (no calendar events)");
}

file sealed class HttpClientFactory : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new();
}
