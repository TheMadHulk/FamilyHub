using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using FamilyHub.Application.Options;

namespace FamilyHub.Infrastructure.Rota;

public static class ApexRotaParser
{
    public const string LongDayTimeLabel = "10:00-22:00";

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
            if (ShouldSkipSheet(sheet))
                continue;

            var staffRow = FindStaffRow(sheet, staffMatch);
            if (staffRow is null) continue;

            var dateHeaders = ReadDateHeaders(sheet);
            if (dateHeaders.Count == 0) continue;

            var inferredYear = InferSheetStartYear(sheet.Name, rangeStartYear, rangeEndYear, dateHeaders[0].Month);
            var year = inferredYear;
            var lastMonth = 0;

            foreach (var header in dateHeaders)
            {
                int yearForDate;
                if (header.Year is int explicitYear)
                {
                    yearForDate = explicitYear;
                }
                else
                {
                    if (lastMonth > 0 && header.Month < lastMonth)
                        year++;
                    lastMonth = header.Month;
                    yearForDate = year;
                    if (header.Day > DateTime.DaysInMonth(yearForDate, header.Month))
                        continue;
                }

                var date = new DateOnly(yearForDate, header.Month, header.Day);
                var cell = sheet.Cell(staffRow.Value, header.Column);
                var raw = cell.GetFormattedString().Trim();
                if (string.IsNullOrWhiteSpace(raw)) continue;

                rows[date] = new ApexRotaRow(date, raw, options.StaffNameMatch, ClassifyFill(cell));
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
        var fourDigit = Regex.Match(sheetName, @"\b(20\d{2})\b");
        if (fourDigit.Success)
            return int.Parse(fourDigit.Groups[1].Value, CultureInfo.InvariantCulture);

        var twoDigit = Regex.Match(sheetName, @"\b(\d{2})\b");
        if (twoDigit.Success)
        {
            var candidate = 2000 + int.Parse(twoDigit.Groups[1].Value, CultureInfo.InvariantCulture);
            if (candidate >= rangeStartYear - 1 && candidate <= rangeEndYear + 1)
                return candidate;
            return candidate;
        }

        if (firstMonth < 9 && (sheetName.Contains("Feb", StringComparison.OrdinalIgnoreCase)
            || sheetName.Contains("June", StringComparison.OrdinalIgnoreCase)
            || sheetName.Contains("Not Released", StringComparison.OrdinalIgnoreCase)))
            return rangeEndYear;

        return rangeStartYear;
    }

    public static ApexCellKind ClassifyRgb(int r, int g, int b)
    {
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;
        if (delta < 28 || max < 80)
            return ApexCellKind.Unspecified;

        double hue;
        if (max == r)
            hue = 60.0 * (((g - b) / (double)delta) % 6);
        else if (max == g)
            hue = 60.0 * (((b - r) / (double)delta) + 2);
        else
            hue = 60.0 * (((r - g) / (double)delta) + 4);
        if (hue < 0)
            hue += 360;

        if (hue is >= 180 and <= 220 && b >= 140 && g >= 120 && r < g)
            return ApexCellKind.Night;

        if (hue is >= 12 and <= 48 && r >= 180 && r > g && g > b && (r - b) >= 70)
            return ApexCellKind.LongDayTenToTen;

        return ApexCellKind.Unspecified;
    }

    private static bool ShouldSkipSheet(IXLWorksheet sheet)
    {
        if (sheet.Visibility != XLWorksheetVisibility.Visible)
            return true;

        var name = sheet.Name;
        return name.Contains("ORGINAL Pattern", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Original Pattern", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Do not alter", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Full Combined", StringComparison.OrdinalIgnoreCase);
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

    private static List<DateHeader> ReadDateHeaders(IXLWorksheet sheet)
    {
        var used = sheet.RangeUsed();
        if (used is null) return [];

        var headers = new List<DateHeader>();
        for (var col = 2; col <= used.LastColumn().ColumnNumber(); col++)
        {
            var cell = sheet.Cell(1, col);
            if (TryReadHeaderDate(cell, out var date))
            {
                headers.Add(new DateHeader(col, date.Day, date.Month, date.Year));
                continue;
            }

            var header = cell.GetFormattedString().Trim();
            if (TryParseDayMonth(header, out var day, out var month))
                headers.Add(new DateHeader(col, day, month, null));
        }

        return headers;
    }

    private static bool TryReadHeaderDate(IXLCell cell, out DateOnly date)
    {
        date = default;
        if (cell.IsEmpty())
            return false;

        if (cell.DataType == XLDataType.DateTime && cell.TryGetValue(out DateTime dateTime))
        {
            date = DateOnly.FromDateTime(dateTime);
            return true;
        }

        if (cell.DataType == XLDataType.Number && IsDateNumberFormat(cell) && cell.TryGetValue(out double serial))
        {
            try
            {
                date = DateOnly.FromDateTime(DateTime.FromOADate(serial));
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        return false;
    }

    private static bool IsDateNumberFormat(IXLCell cell)
    {
        var formatId = cell.Style.DateFormat.NumberFormatId;
        if (formatId is >= 14 and <= 22)
            return true;

        var format = cell.Style.DateFormat.Format;
        return !string.IsNullOrWhiteSpace(format)
            && format.Contains('d', StringComparison.OrdinalIgnoreCase)
            && (format.Contains('m', StringComparison.OrdinalIgnoreCase)
                || format.Contains('y', StringComparison.OrdinalIgnoreCase));
    }

    private static ApexCellKind ClassifyFill(IXLCell cell)
    {
        var fill = cell.Style.Fill;
        if (fill.PatternType is XLFillPatternValues.None)
            return ApexCellKind.Unspecified;

        var color = fill.BackgroundColor;
        if (color.ColorType != XLColorType.Color)
            return ApexCellKind.Unspecified;

        var rgb = color.Color;
        return ClassifyRgb(rgb.R, rgb.G, rgb.B);
    }

    private readonly record struct DateHeader(int Column, int Day, int Month, int? Year);
}

public enum ApexCellKind
{
    Unspecified,
    Night,
    LongDayTenToTen
}

public record ApexRotaRow(DateOnly Date, string RawShift, string StaffName, ApexCellKind Kind = ApexCellKind.Unspecified);
