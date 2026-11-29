using ClosedXML.Excel;
using Torqd.Api.Services;
using Xunit;

namespace Torqd.Tests;

public class DateFormatsTests
{
    [Fact]
    public void Text_is_zero_padded_month_day_year()
    {
        Assert.Equal("11/28/2026", DateFormats.Day(new DateTime(2026, 11, 28)));
        Assert.Equal("01/05/2026 8:30 PM", DateFormats.DateTime(new DateTime(2026, 1, 5, 20, 30, 0)));
        Assert.Equal(new DateTime(2026, 3, 9), DateFormats.ParseDayKey("2026-03-09"));
    }

    [Fact]
    public void Excel_cells_stay_dates_with_mm_dd_yyyy_display()
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("S");
        Torqd.Api.Projects.ProjectEndpoints.Table(ws, ["Day", "When"], [new object?[] { new DateTime(2026, 11, 28), new DateTime(2026, 7, 7, 8, 5, 0, DateTimeKind.Utc) }]);
        Assert.Equal(XLDataType.DateTime, ws.Cell(2, 1).DataType);
        Assert.Equal("mm/dd/yyyy", ws.Cell(2, 1).Style.DateFormat.Format);
        Assert.Equal("mm/dd/yyyy h:mm AM/PM", ws.Cell(2, 2).Style.DateFormat.Format);
        Assert.Equal("11/28/2026", ws.Cell(2, 1).GetFormattedString());
    }
}
