using ClosedXML.Excel;
using FamilyHub.Application.Options;
using FamilyHub.Infrastructure.Rota;

var path = args[0];
using var stream = File.OpenRead(path);
var rows = ApexRotaParser.Parse(stream, Path.GetFileName(path), new RotaOptions());
Console.WriteLine($"Parsed {rows.Count} shifts from {Path.GetFileName(path)}");
Console.WriteLine($"Range: {rows.Min(r => r.Date):yyyy-MM-dd} to {rows.Max(r => r.Date):yyyy-MM-dd}");
Console.WriteLine($"Long days (7.5): {rows.Count(r => r.RawShift is "7.5" or "7.50")}");
Console.WriteLine($"Nights (11.25): {rows.Count(r => r.RawShift is "11.25")}");
Console.WriteLine($"Off (0): {rows.Count(r => r.RawShift is "0" or "0.0")}");
Console.WriteLine("Sample week:");
foreach (var r in rows.Where(r => r.Date >= new DateOnly(2025, 9, 15) && r.Date <= new DateOnly(2025, 9, 21)))
    Console.WriteLine($"  {r.Date:ddd d MMM}: {r.RawShift}");
