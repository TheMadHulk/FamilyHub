using ClosedXML.Excel;
using FamilyHub.Infrastructure.Rota;
using FamilyHub.Application.Options;
using FamilyHub.Infrastructure;
using FamilyHub.Domain.Enums;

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

    [Fact]
    public void ParseYearRangeFromFileName_ReadsDec2026ToFeb2028()
    {
        var (start, end) = ApexRotaParser.ParseYearRangeFromFileName(
            "Apex Dec 2026 - Feb 2028 - updated Aug 26.xlsx");
        Assert.Equal(2026, start);
        Assert.Equal(2028, end);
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
    public void InferSheetStartYear_Dec26SheetStartsIn2026()
    {
        var year = ApexRotaParser.InferSheetStartYear("Apex Dec 26-Feb 28", 2026, 2028, 11);
        Assert.Equal(2026, year);
    }

    [Theory]
    [InlineData(0x88, 0xBE, 0xD1, ApexCellKind.Night)]
    [InlineData(0xED, 0x7D, 0x31, ApexCellKind.LongDayTenToTen)]
    [InlineData(0xA7, 0x5D, 0xB3, ApexCellKind.Unspecified)]
    [InlineData(0xE6, 0x6C, 0x6C, ApexCellKind.Unspecified)]
    public void ClassifyRgb_MapsOrangeAndSkyBlue(int r, int g, int b, ApexCellKind expected)
    {
        Assert.Equal(expected, ApexRotaParser.ClassifyRgb(r, g, b));
    }

    [Fact]
    public void Parse_DateSerialHeaders_KeepLeapDayAndColors()
    {
        using var workbook = new XLWorkbook();
        var hidden = workbook.AddWorksheet("ORGINAL Pattern Defunked");
        hidden.Visibility = XLWorksheetVisibility.Hidden;
        hidden.Cell(1, 2).Value = new DateTime(2026, 12, 1);
        hidden.Cell(2, 1).Value = "Binta";
        hidden.Cell(2, 2).Value = 11.25;

        var sheet = workbook.AddWorksheet("Apex Dec 26-Feb 28");
        sheet.Cell(1, 2).Value = new DateTime(2026, 11, 9);
        sheet.Cell(1, 2).Style.DateFormat.Format = "d-mmm";
        sheet.Cell(1, 3).Value = new DateTime(2028, 2, 29);
        sheet.Cell(1, 3).Style.DateFormat.Format = "d-mmm";
        sheet.Cell(1, 4).Value = new DateTime(2028, 3, 1);
        sheet.Cell(1, 4).Style.DateFormat.Format = "d-mmm";
        sheet.Cell(2, 1).Value = "Binta For Review 12/04/27";
        sheet.Cell(2, 2).Value = 11.25;
        sheet.Cell(2, 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#88BED1");
        sheet.Cell(2, 3).Value = 11.25;
        sheet.Cell(2, 3).Style.Fill.BackgroundColor = XLColor.FromHtml("#ED7D31");
        sheet.Cell(2, 4).Value = 0;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;

        var rows = ApexRotaParser.Parse(
            stream,
            "Apex Dec 2026 - Feb 2028 - updated Aug 26.xlsx",
            new RotaOptions());

        Assert.Equal(3, rows.Count);
        Assert.Contains(rows, r => r.Date == new DateOnly(2026, 11, 9) && r.Kind == ApexCellKind.Night);
        Assert.Contains(rows, r => r.Date == new DateOnly(2028, 2, 29) && r.Kind == ApexCellKind.LongDayTenToTen);
        Assert.Contains(rows, r => r.Date == new DateOnly(2028, 3, 1) && r.RawShift == "0");
        Assert.DoesNotContain(rows, r => r.Date == new DateOnly(2026, 12, 1));
    }

    [Fact]
    public void Parse_RealApexFile_IncludesLeapDayWithoutThrowing()
    {
        var path = @"C:\Users\madhu\Downloads\Apex Dec 2026 - Feb 2028 - updated Aug 26.xlsx";
        if (!File.Exists(path)) return;

        using var stream = File.OpenRead(path);
        var rows = ApexRotaParser.Parse(stream, Path.GetFileName(path), new RotaOptions());

        Assert.NotEmpty(rows);
        Assert.Contains(rows, r => r.Date == new DateOnly(2028, 2, 29));
        Assert.Contains(rows, r => r.Kind == ApexCellKind.Night);
        Assert.DoesNotContain(rows, r => r.Date.Year > 2028);
        Assert.Equal(
            ShiftType.Night,
            RotaService.ResolveShiftType("11.25", ApexCellKind.Night));
        Assert.Equal(
            ShiftType.LongDay,
            RotaService.ResolveShiftType("11.25", ApexCellKind.LongDayTenToTen));
        Assert.Equal(
            ShiftType.Off,
            RotaService.ResolveShiftType("0", ApexCellKind.Night));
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
