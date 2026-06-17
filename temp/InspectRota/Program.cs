using System.Globalization;
using ClosedXML.Excel;
using FamilyHub.Application.Options;
using FamilyHub.Infrastructure;
using FamilyHub.Infrastructure.Rota;

var filePath = args.Length > 0
    ? args[0]
    : @"c:\Users\madhu\Downloads\APEX ROTA Sept 2025-Dec 2026 Version 2 - Updated Apr 26-1.xlsx";
var fileName = Path.GetFileName(filePath);

await using var stream = File.OpenRead(filePath);
var options = new RotaOptions { DefaultFamilyMemberName = "Binta", StaffNameMatch = "Binta" };
var rows = ApexRotaParser.Parse(stream, fileName, options);

var targetWeek = rows.Where(r => r.Date >= new DateOnly(2026, 6, 15) && r.Date <= new DateOnly(2026, 6, 21)).ToList();
Console.WriteLine($"Parsed {rows.Count} rows total. Week 15-21 Jun 2026:");
foreach (var row in targetWeek)
{
    var shift = RotaService.ParseShiftType(row.RawShift);
    Console.WriteLine($"  {row.Date:ddd dd MMM}: raw='{row.RawShift}' -> {shift}");
}

var jun17 = rows.FirstOrDefault(r => r.Date == new DateOnly(2026, 6, 17));
Console.WriteLine(jun17 is null
    ? "June 17: NO ROW (blank/off - skipped by parser)"
    : $"June 17: raw='{jun17.RawShift}' -> {RotaService.ParseShiftType(jun17.RawShift)}");

// Show sheet names and raw cell for 17-Jun from June sheet
stream.Position = 0;
using var wb = new XLWorkbook(stream);
foreach (var sheet in wb.Worksheets)
{
    if (!sheet.Name.Contains("June", StringComparison.OrdinalIgnoreCase)
        && !sheet.Name.Contains("Jun", StringComparison.OrdinalIgnoreCase))
        continue;

    Console.WriteLine($"\nSheet: {sheet.Name}");
    int? staffRow = null;
    var used = sheet.RangeUsed();
    if (used is null) continue;
    for (var row = 1; row <= used.LastRow().RowNumber(); row++)
    {
        var name = sheet.Cell(row, 1).GetFormattedString().Trim();
        if (name.Contains("Binta", StringComparison.OrdinalIgnoreCase))
        {
            staffRow = row;
            break;
        }
    }
    if (staffRow is null) { Console.WriteLine("  Binta row not found"); continue; }

    for (var col = 2; col <= used.LastColumn().ColumnNumber(); col++)
    {
        var header = sheet.Cell(1, col).GetFormattedString().Trim();
        if (header.StartsWith("17-", StringComparison.OrdinalIgnoreCase))
        {
            var raw = sheet.Cell(staffRow.Value, col).GetFormattedString().Trim();
            var value = sheet.Cell(staffRow.Value, col).GetString();
            Console.WriteLine($"  Header '{header}' col {col}: formatted='{raw}' value='{value}'");
        }
    }
}
