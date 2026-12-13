using ClosedXML.Excel;
using Torqd.Api.Forms;

namespace Torqd.Tests;

public class OrderNumbersFillTests
{
    static byte[] Form(Action<IXLWorksheet> build)
    {
        using var wb = new XLWorkbook();
        build(wb.AddWorksheet("Test Report"));
        var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    static IXLWorksheet Read(byte[] file) => new XLWorkbook(new MemoryStream(file)).Worksheet(1);

    [Fact]
    public void Numbers_go_in_the_box_after_each_label_including_merged_ones()
    {
        var blank = Form(ws =>
        {
            ws.Cell("A6").Value = "DMA Part Number:";
            ws.Range("B6:D6").Merge();
            ws.Range("E6:F6").Merge().FirstCell().Value = "Drawing Number:";
            ws.Range("G6:H6").Merge();
        });

        var sheet = Read(OrderNumbersFill.Apply(blank, "Test Form.xlsx", "00123-A", "TD-100"));

        Assert.Equal("00123-A", sheet.Cell("B6").GetString());
        Assert.Equal("TD-100", sheet.Cell("G6").GetString());
    }

    [Theory]
    [InlineData("Inspected By:")]
    [InlineData("Tested By:")]
    public void The_inspector_goes_beside_the_label_and_a_name_already_there_stays(string label)
    {
        var blank = Form(ws =>
        {
            ws.Cell("A8").Value = label;
            ws.Range("B8:D8").Merge();
            ws.Cell("E8").Value = "Inspection Date:";
        });

        var filled = OrderNumbersFill.Apply(blank, "Test Form.xlsx", null, null, "Test Person");

        Assert.Equal("Test Person", Read(filled).Cell("B8").GetString());
        Assert.Equal("", Read(filled).Cell("F8").GetString());
        Assert.Equal(filled, OrderNumbersFill.Apply(filled, "Test Form.xlsx", null, null, "Someone Else"));
    }

    [Fact]
    public void Other_part_numbers_filled_boxes_and_lower_rows_are_left_alone()
    {
        var blank = Form(ws =>
        {
            ws.Cell("A6").Value = "OE Part Number:";
            ws.Cell("C6").Value = "Part Number:";
            ws.Cell("D6").Value = "already typed";
            ws.Cell("A40").Value = "Drawing Number:";
        });

        var filled = OrderNumbersFill.Apply(blank, "Test Form.xlsx", "TEST-100", "TD-100");

        Assert.Equal(blank, filled);
    }

    [Fact]
    public void A_file_that_is_not_an_Excel_workbook_is_copied_as_it_is()
    {
        byte[] file = [1, 2, 3, 4];
        Assert.Equal(file, OrderNumbersFill.Apply(file, "Test Form.docx", "TEST-100", "TD-100"));
        Assert.Equal(file, OrderNumbersFill.Apply(file, "Test Form.xlsx", "TEST-100", "TD-100"));
    }
}
