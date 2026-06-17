using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using FamilyHub.Application.Options;

namespace FamilyHub.Infrastructure.Rota;

public static class ApexRotaParser
{
    private static readonly string[] SkippedSheets =
    [
        "ORGINAL Pattern - Do not alter",
        "Full Combined Rota"
    ];

    private static readonly Dictionary<string, int> MonthMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["jan"] = 1, ["january"] = 1,
        ["feb"] = 2, ["february"] = 2,
        ["mar"] = 3, ["march"] = 3,
        ["apr"] = 4, ["april"] = 4,
        ["may"] = 5,
        ["jun"] = 6, ["june"] = 6,
        ["jul"] = 7, ["july"] = 7,
        ["aug"] = 8, ["august"] = 8,
        ["sep"] = 9, ["sept"] = 9, ["september"] = 9,
        ["oct"] = 10, ["october"] = 10,
        ["nov"] = 11, ["november"] = 11,
        ["dec"] = 12, ["december"] = 12
    };

    public static List<ApexRotaRow> Parse(Stream stream, string fileName, RotaOptions options)
    {
        using var workbook = new XLWorkbook(stream);
        var (rangeStartYear, rangeEndYear) = ParseYearRangeFromFileName(fileName);
        var staffMatch = options.StaffNameMatch;
        var rows = new Dictionary<DateOnly, ApexRotaRow>();

        foreach (var sheet in workbook.Worksheets)
        {
            if (SkippedSheets.Any(s => sheet.Name.Contains(s, StringComparison.OrdinalIgnoreCase)))
                continue;

            var staffRow = FindStaffRow(sheet, staffMatch);
            if (staffRow is null) continue;

            var dateHeaders = ReadDateHeaders(sheet);
            if (dateHeaders.Count == 0) continue;

            var year = InferSheetStartYear(sheet.Name, rangeStartYear, rangeEndYear, dateHeaders[0].Month);
            var lastMonth = 0;

            foreach (var (column, day, month) in dateHeaders)
            {
                if (lastMonth > 0 && month < lastMonth)
                    year++;
                lastMonth = month;

                var date = new DateOnly(year, month, day);
                var raw = sheet.Cell(staffRow.Value, column).GetFormattedString().Trim();
                if (string.IsNullOrWhiteSpace(raw)) continue;

                rows[date] = new ApexRotaRow(date, raw, options.StaffNameMatch);
            }
        }

        return rows.Values.OrderBy(r => r.Date).ToList();
    }

    public static (int StartYear, int EndYear) ParseYearRangeFromFileName(string fileName)
    {
        var years = Regex.Matches(fileName, @"\b(20\d{2})\b")
            .Select(m => int.Parse(m.Value, CultureInfo.InvariantCulture))
            .Distinct()
            .OrderBy(y => y)
            .ToList();

        if (years.Count >= 2)
            return (years[0], years[^1]);
        if (years.Count == 1)
            return (years[0], years[0]);

        return (DateTime.Today.Year, DateTime.Today.Year);
    }

    private static int? FindStaffRow(IXLWorksheet sheet, string staffMatch)
    {
        var used = sheet.RangeUsed();
        if (used is null) return null;

        for (var row = 1; row <= used.LastRow().RowNumber(); row++)
        {
            var name = sheet.Cell(row, 1).GetFormattedString().Trim();
            if (name.Contains(staffMatch, StringComparison.OrdinalIgnoreCase))
                return row;
        }

        return null;
    }

    private static List<(int Column, int Day, int Month)> ReadDateHeaders(IXLWorksheet sheet)
    {
        var used = sheet.RangeUsed();
        if (used is null) return [];

        var headers = new List<(int, int, int)>();
        for (var col = 2; col <= used.LastColumn().ColumnNumber(); col++)
        {
            var header = sheet.Cell(1, col).GetFormattedString().Trim();
            if (TryParseDayMonth(header, out var day, out var month))
                headers.Add((col, day, month));
        }

        return headers;
    }

    public static bool TryParseDayMonth(string header, out int day, out int month)
    {
        day = 0;
        month = 0;
        var match = Regex.Match(header.Trim(), @"^(\d{1,2})-([A-Za-z]+)$");
        if (!match.Success) return false;

        day = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var monthText = match.Groups[2].Value;
        if (!MonthMap.TryGetValue(monthText, out month))
            return false;

        return day >= 1 && day <= 31;
    }

    public static int InferSheetStartYear(string sheetName, int rangeStartYear, int rangeEndYear, int firstMonth)
    {
        if (Regex.IsMatch(sheetName, @"\b26\b") || sheetName.Contains("2026", StringComparison.OrdinalIgnoreCase))
            return rangeEndYear;

        if (firstMonth < 9 && (sheetName.Contains("Feb", StringComparison.OrdinalIgnoreCase)
            || sheetName.Contains("June", StringComparison.OrdinalIgnoreCase)
            || sheetName.Contains("Not Released", StringComparison.OrdinalIgnoreCase)))
            return rangeEndYear;

        return rangeStartYear;
    }
}

public record ApexRotaRow(DateOnly Date, string RawShift, string StaffName);
