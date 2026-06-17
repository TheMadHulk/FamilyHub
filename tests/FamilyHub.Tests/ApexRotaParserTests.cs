using FamilyHub.Infrastructure.Rota;
using FamilyHub.Application.Options;
using FamilyHub.Infrastructure;

namespace FamilyHub.Tests;

public class ApexRotaParserTests
{
    [Theory]
    [InlineData("15-Sept", 15, 9)]
    [InlineData("1-Oct", 1, 10)]
    [InlineData("31-Jan", 31, 1)]
    public void TryParseDayMonth_ParsesApexHeaders(string header, int day, int month)
    {
        Assert.True(ApexRotaParser.TryParseDayMonth(header, out var d, out var m));
        Assert.Equal(day, d);
        Assert.Equal(month, m);
    }

    [Fact]
    public void ParseYearRangeFromFileName_ReadsYears()
    {
        var (start, end) = ApexRotaParser.ParseYearRangeFromFileName(
            "APEX ROTA Sept 2025-Dec 2026 Version 2 - Updated Apr 26.xlsx");
        Assert.Equal(2025, start);
        Assert.Equal(2026, end);
    }

    [Theory]
    [InlineData("Rota Sept - Jan ", 9, 2025)]
    [InlineData("Feb-June", 2, 2026)]
    [InlineData("June 26-Dec 26", 6, 2026)]
    public void InferSheetStartYear_UsesSheetContext(string sheet, int firstMonth, int expectedYear)
    {
        var year = ApexRotaParser.InferSheetStartYear(sheet, 2025, 2026, firstMonth);
        Assert.Equal(expectedYear, year);
    }

    [Fact]
    public void Parse_ApexFile_FindsBintaShifts()
    {
        var path = @"c:\Users\madhu\Downloads\APEX ROTA Sept 2025-Dec 2026 Version 2 - Updated Apr 26.xlsx";
        if (!File.Exists(path)) return;

        using var stream = File.OpenRead(path);
        var rows = ApexRotaParser.Parse(stream, Path.GetFileName(path), new RotaOptions());
        Assert.NotEmpty(rows);
        Assert.Contains(rows, r => r.Date == new DateOnly(2025, 9, 15));
        Assert.Contains(rows, r => r.RawShift == "11.25");
    }
}

public class RotaShiftTypeTests
{
    [Theory]
    [InlineData("0", FamilyHub.Domain.Enums.ShiftType.Off)]
    [InlineData("7.5", FamilyHub.Domain.Enums.ShiftType.LongDay)]
    [InlineData("11.25", FamilyHub.Domain.Enums.ShiftType.LongDay)]
    [InlineData("8:15 am - 8:15 pm", FamilyHub.Domain.Enums.ShiftType.LongDay)]
    [InlineData("8:15 pm - 8:15 am", FamilyHub.Domain.Enums.ShiftType.Night)]
    [InlineData("AL", FamilyHub.Domain.Enums.ShiftType.AnnualLeave)]
    public void ParseShiftType_MapsApexHours(string raw, FamilyHub.Domain.Enums.ShiftType expected)
    {
        Assert.Equal(expected, RotaService.ParseShiftType(raw));
    }
}
