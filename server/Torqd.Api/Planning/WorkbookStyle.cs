using ClosedXML.Excel;

namespace Torqd.Api.Planning;

/// <summary>Shared look for the planning workbooks: a title bar, a header block, bordered grids, print setup, and
/// unlocked input cells on a protected sheet so the layout and formulas can't be broken by accident.</summary>
public static class Wb
{
    public static readonly XLColor Ink = XLColor.FromHtml("#1F2937");
    public static readonly XLColor Band = XLColor.FromHtml("#1E3A5F");
    public static readonly XLColor Head = XLColor.FromHtml("#DCE6F1");
    public static readonly XLColor Input = XLColor.FromHtml("#FFFDE7");
    public static readonly XLColor CalcFill = XLColor.FromHtml("#EEF2F7");
    public static readonly XLColor Good = XLColor.FromHtml("#D9F2DF");
    public static readonly XLColor Warn = XLColor.FromHtml("#FFF1C2");
    public static readonly XLColor Bad = XLColor.FromHtml("#F8D3CF");

    public static IXLWorksheet Sheet(XLWorkbook wb, string name, string title, int lastCol, bool landscape = true)
    {
        var ws = wb.AddWorksheet(name.Length > 31 ? name[..31] : name);
        ws.Style.Font.FontName = "Calibri";
        ws.Style.Font.FontSize = 10;
        ws.Style.Font.FontColor = Ink;
        var t = ws.Range(1, 1, 1, lastCol);
        t.Merge().Value = title;
        t.Style.Font.Bold = true; t.Style.Font.FontSize = 14; t.Style.Font.FontColor = XLColor.White;
        t.Style.Fill.BackgroundColor = Band; t.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        ws.Row(1).Height = 24;
        ws.PageSetup.PageOrientation = landscape ? XLPageOrientation.Landscape : XLPageOrientation.Portrait;
        ws.PageSetup.PaperSize = XLPaperSize.LetterPaper;
        ws.PageSetup.FitToPages(1, 0);
        ws.PageSetup.Margins.SetLeft(0.3).SetRight(0.3).SetTop(0.4).SetBottom(0.5);
        ws.PageSetup.Footer.Left.AddText("&A");
        ws.PageSetup.Footer.Center.AddText("&F");
        ws.PageSetup.Footer.Right.AddText("Page &P of &N");
        ws.SheetView.ZoomScale = 90;
        return ws;
    }

    /// <summary>A label cell and an input cell (merged across <paramref name="span"/> columns), with an optional starting value.</summary>
    public static IXLRange Field(IXLWorksheet ws, int row, int col, string label, object? value = null, int span = 2, int labelSpan = 1)
    {
        var l = ws.Range(row, col, row, col + labelSpan - 1);
        if (labelSpan == 1 && ws.Column(col).Width < 14) ws.Column(col).Width = 14;
        if (labelSpan > 1) l.Merge();
        l.FirstCell().Value = label;
        l.Style.Font.Bold = true; l.Style.Fill.BackgroundColor = Head; l.Style.Alignment.WrapText = true;
        l.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        var v = ws.Range(row, col + labelSpan, row, col + labelSpan + span - 1);
        if (span > 1) v.Merge();
        Put(v.FirstCell(), value);
        In(v);
        return v;
    }

    public static void In(IXLRange r)
    {
        r.Style.Fill.BackgroundColor = Input;
        r.Style.Protection.Locked = false;
        r.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        r.Style.Alignment.WrapText = true;
        r.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
    }

    public static void Put(IXLCell c, object? v)
    {
        switch (v)
        {
            case null: break;
            case DateOnly d: c.Value = d.ToDateTime(TimeOnly.MinValue); c.Style.DateFormat.Format = "mm/dd/yyyy"; break;
            case DateTime dt: c.Value = dt; c.Style.DateFormat.Format = "mm/dd/yyyy"; break;
            case decimal m: c.Value = m; break;
            case int i: c.Value = i; break;
            case double db: c.Value = db; break;
            case bool b: c.Value = b ? "Yes" : "No"; break;
            default: c.Value = v.ToString(); break;
        }
    }

    /// <summary>A grid: header row, then <paramref name="rows"/> input rows (or the data given). Returns the first data row.</summary>
    public static int Grid(IXLWorksheet ws, int row, (string Head, double Width)[] cols, int rows, IReadOnlyList<object?[]>? data = null, int col = 1)
    {
        for (var i = 0; i < cols.Length; i++)
        {
            var h = ws.Cell(row, col + i);
            h.Value = cols[i].Head;
            h.Style.Font.Bold = true; h.Style.Fill.BackgroundColor = Head; h.Style.Alignment.WrapText = true;
            h.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center; h.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            h.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            if (cols[i].Width > 0) ws.Column(col + i).Width = cols[i].Width;
        }
        ws.Row(row).Height = 42;
        var first = row + 1;
        var n = Math.Max(rows, data?.Count ?? 0);
        var body = ws.Range(first, col, first + n - 1, col + cols.Length - 1);
        In(body);
        body.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        for (var r = first; r < first + n; r++) ws.Row(r).Height = 18;
        if (data is not null)
            for (var r = 0; r < data.Count; r++)
                for (var c = 0; c < Math.Min(cols.Length, data[r].Length); c++) Put(ws.Cell(first + r, col + c), data[r][c]);
        ws.SheetView.FreezeRows(row);
        ws.PageSetup.SetRowsToRepeatAtTop(row, row);
        return first;
    }

    public static void Calc(IXLRange r)
    {
        r.Style.Fill.BackgroundColor = CalcFill;
        r.Style.Protection.Locked = true;
        r.Style.Font.Bold = true;
        r.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
    }

    public static void List(IXLRange r, params string[] options) =>
        r.CreateDataValidation().List("\"" + string.Join(",", options) + "\"", true);

    public static void Whole(IXLRange r, int min, int max)
    {
        var v = r.CreateDataValidation();
        v.WholeNumber.Between(min, max);
        v.ErrorTitle = "Rating"; v.ErrorMessage = $"Enter a whole number from {min} to {max}.";
    }

    /// <summary>Protects the sheet (no password) so only the yellow input cells can be typed in. Unprotect from the Review tab.</summary>
    public static void Lock(IXLWorksheet ws) =>
        ws.Protect().AllowElement(XLSheetProtectionElements.FormatColumns | XLSheetProtectionElements.FormatRows | XLSheetProtectionElements.AutoFilter | XLSheetProtectionElements.Sort);

    public static void Signature(IXLWorksheet ws, int row, int lastCol, params string[] who)
    {
        var per = Math.Max(2, lastCol / Math.Max(1, who.Length));
        for (var i = 0; i < who.Length; i++)
        {
            var c = 1 + i * per;
            Field(ws, row, c, who[i], null, Math.Max(1, per - 1));
            Field(ws, row + 1, c, "Date", null, Math.Max(1, per - 1));
        }
    }

    public static byte[] Bytes(XLWorkbook wb)
    {
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
