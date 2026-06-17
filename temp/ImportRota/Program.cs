using FamilyHub.Application.Options;
using FamilyHub.Infrastructure;
using FamilyHub.Infrastructure.Data;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;

BsonSerializer.RegisterSerializer(new GuidSerializer(GuidRepresentation.Standard));

var connectionString = args.Length > 0 ? args[0] : "";
var rotaPath = args.Length > 1
    ? args[1]
    : @"C:\Users\madhu\Fam Dash\temp\rota-copy.xlsx";

if (string.IsNullOrWhiteSpace(connectionString))
{
    Console.WriteLine("Usage: ImportRota <mongoConnectionString> [rotaPath]");
    return 1;
}

var client = new MongoClient(connectionString);
var db = new FamilyHubDatabase(client.GetDatabase("familyhub"));
var rota = new RotaService(
    db,
    Options.Create(new RotaOptions()),
    new HttpClientFactory(),
    new Microsoft.Extensions.Caching.Memory.MemoryCache(
        new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()));

var jun17Before = await db.Shifts
    .Find(s => s.Date == new DateOnly(2026, 6, 17))
    .FirstOrDefaultAsync();
Console.WriteLine($"Before import - Jun 17 shift: {jun17Before?.ShiftType}");

var bintaEventsBefore = await db.CalendarEvents
    .Find(e => e.StartUtc >= new DateTime(2026, 6, 17, 0, 0, 0, DateTimeKind.Utc)
        && e.StartUtc < new DateTime(2026, 6, 18, 0, 0, 0, DateTimeKind.Utc))
    .ToListAsync();
Console.WriteLine("Before import - Jun 17 calendar events:");
foreach (var e in bintaEventsBefore)
    Console.WriteLine($"  {e.Title} ({e.EventType})");

await using var stream = File.OpenRead(rotaPath);
var count = await rota.ImportAsync(stream, Path.GetFileName(rotaPath), null);
Console.WriteLine($"Imported {count} shifts");

var jun17After = await db.Shifts
    .Find(s => s.Date == new DateOnly(2026, 6, 17))
    .FirstOrDefaultAsync();
Console.WriteLine($"After import - Jun 17 shift: {jun17After?.ShiftType}");

var eventsAfter = await db.CalendarEvents
    .Find(e => e.StartUtc >= new DateTime(2026, 6, 17, 0, 0, 0, DateTimeKind.Utc)
        && e.StartUtc < new DateTime(2026, 6, 18, 0, 0, 0, DateTimeKind.Utc))
    .ToListAsync();
Console.WriteLine("After import - Jun 17 calendar events:");
foreach (var e in eventsAfter)
    Console.WriteLine($"  {e.Title} ({e.EventType})");

return 0;

file sealed class HttpClientFactory : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new();
}
