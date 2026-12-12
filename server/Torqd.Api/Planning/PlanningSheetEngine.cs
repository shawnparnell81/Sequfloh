using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;

namespace Torqd.Api.Planning;

/// <summary>
/// Turns a planning workbook into the sheet people fill in the app, and writes their cells back into that same workbook.
/// The workbook built for download is the layout: same sheets, headers, columns and formulas. Yellow (unlocked) cells are
/// typed; grey formula cells are worked out by the workbook. Blank stays blank.
/// </summary>
public static class PlanningSheetEngine
{
    public sealed record Book(IReadOnlyList<Sheet> Sheets);
    public sealed record Sheet(string Name, string Title, bool Landscape, double[] Widths, IReadOnlyList<Row> Rows, int? GridFirst, int? GridLast, bool CanAdd);
    public sealed record Row(int Number, IReadOnlyList<Cell> Cells);
    public sealed record Cell(int Col, int ColSpan, int RowSpan, string Kind, string Text, string? Fill, bool Bold, bool Italic, string[]? Options, int? Min, int? Max, bool Date);
    public sealed record GridSize(string Sheet, int Rows);
    public sealed record Input(string Sheet, int Row, int Col, string? Value);

    const int MaxGridRows = 400;

    /// <summary>Row grids people can add to and take away: the FMEA chains, the control plan, and the APQP timing list.</summary>
    public static bool CanAddRows(string name) =>
        name.Contains("FMEA", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Control Plan", StringComparison.OrdinalIgnoreCase)
        || name.Equals("APQP Timing & Gates", StringComparison.Ordinal);

    public static Book Read(byte[] xlsx)
    {
        using var wb = new XLWorkbook(new MemoryStream(xlsx));
        TryRecalc(wb);
        return new Book(wb.Worksheets.Select(ReadSheet).ToList());
    }

    /// <summary>
    /// Starts from the template (so formulas stay the ones in the workbook), sizes the addable grids, then writes typed cells.
    /// A typed cell is written only when that cell is an input. Formulas are left alone and calculated.
    /// </summary>
    public static byte[] Fill(byte[] template, IReadOnlyList<GridSize>? grids, IReadOnlyList<Input>? inputs)
    {
        using var wb = new XLWorkbook(new MemoryStream(template));
        foreach (var ws in wb.Worksheets) Unprotect(ws);
        foreach (var g in grids ?? [])
        {
            var ws = wb.Worksheets.FirstOrDefault(s => s.Name == g.Sheet);
            if (ws is null || !CanAddRows(ws.Name)) continue;
            var (first, last) = FindGrid(ws);
            if (first is null || last is null) continue;
            var have = last.Value - first.Value + 1;
            var want = Math.Clamp(g.Rows, 1, MaxGridRows);
            while (have < want) { AddRow(ws, first.Value + have - 1); have++; }
            while (have > want) { ws.Row(first.Value + have - 1).Delete(); have--; }
        }
        foreach (var i in inputs ?? [])
        {
            var ws = wb.Worksheets.FirstOrDefault(s => s.Name == i.Sheet);
            if (ws is null) continue;
            if (i.Row < 1 || i.Col < 1 || i.Row > 5000 || i.Col > 100) continue;
            var cell = ws.Cell(i.Row, i.Col);
            if (cell.HasFormula || cell.Style.Protection.Locked) continue;
            Write(cell, i.Value);
        }
        MarkCritical(wb);
        TryRecalc(wb);
        foreach (var ws in wb.Worksheets) Wb.Lock(ws);
        return Wb.Bytes(wb);
    }

    /// <summary>Severity 9 or 10 fills a blank Class cell with CC. A class the person already typed is left as they typed it.</summary>
    static void MarkCritical(XLWorkbook wb)
    {
        foreach (var ws in wb.Worksheets.Where(w => w.Name.Contains("FMEA", StringComparison.OrdinalIgnoreCase)))
        {
            var (first, last) = FindGrid(ws);
            if (first is null || last is null) continue;
            for (var r = first.Value; r <= last.Value; r++)
            {
                var severity = ws.Cell(r, 5);
                if (severity.HasFormula || !IsNineOrTen(severity)) continue;
                var cls = ws.Cell(r, 6);
                if (cls.HasFormula || cls.Style.Protection.Locked || !string.IsNullOrWhiteSpace(cls.GetString())) continue;
                cls.Value = "CC";
            }
        }
    }

    static bool IsNineOrTen(IXLCell cell)
    {
        if (cell.IsEmpty()) return false;
        if (cell.TryGetValue(out double n) && n is 9 or 10) return true;
        var text = cell.GetString().Trim();
        return text is "9" or "10";
    }

    static Sheet ReadSheet(IXLWorksheet ws)
    {
        var used = ws.RangeUsed();
        var rows = new List<Row>();
        if (used is null)
            return new Sheet(ws.Name, ws.Name, ws.PageSetup.PageOrientation == XLPageOrientation.Landscape, [], rows, null, null, CanAddRows(ws.Name));
        var lastRow = Math.Min(used.LastRow().RowNumber(), 500);
        var lastCol = Math.Min(used.LastColumn().ColumnNumber(), 40);
        var covered = Covered(ws, lastRow, lastCol);
        var rules = Rules(ws);
        for (var r = 1; r <= lastRow; r++)
        {
            var cells = new List<Cell>();
            for (var c = 1; c <= lastCol; c++)
            {
                if (covered.Contains((r, c))) continue;
                var cell = ws.Cell(r, c);
                var merge = Merge(ws, r, c, lastRow, lastCol);
                if (merge.RowSpan == 0) continue;
                var (opts, min, max) = RuleFor(rules, cell);
                var date = (cell.Style.DateFormat.Format ?? "").Contains('y', StringComparison.OrdinalIgnoreCase) || (cell.Style.DateFormat.Format ?? "").Contains('d', StringComparison.OrdinalIgnoreCase);
                cells.Add(new Cell(c, merge.ColSpan, merge.RowSpan, Kind(cell), Text(cell), FillOf(cell), cell.Style.Font.Bold, cell.Style.Font.Italic, opts, min, max, date && !cell.HasFormula));
            }
            if (cells.Count > 0) rows.Add(new Row(r, cells));
        }
        var (first, last) = FindGrid(ws);
        var widths = Enumerable.Range(1, lastCol).Select(c => ws.Column(c).Width).ToArray();
        var title = ws.Cell(1, 1).GetString();
        if (string.IsNullOrWhiteSpace(title)) title = ws.Name;
        return new Sheet(ws.Name, title, ws.PageSetup.PageOrientation == XLPageOrientation.Landscape, widths, rows, first, last, CanAddRows(ws.Name));
    }

    static string Kind(IXLCell cell)
    {
        if (cell.Address.RowNumber == 1 && cell.Style.Font.FontColor.Equals(XLColor.White)) return "title";
        if (cell.HasFormula) return "calc";
        if (!cell.Style.Protection.Locked) return "input";
        return "label";
    }

    static string Text(IXLCell cell)
    {
        if (cell.HasFormula && cell.FormulaA1.Contains("HYPERLINK", StringComparison.OrdinalIgnoreCase)) return "Open sheet";
        if (cell.IsEmpty() && !cell.HasFormula) return "";
        try
        {
            if (cell.DataType == XLDataType.DateTime) return cell.GetDateTime().ToString("MM/dd/yyyy", CultureInfo.InvariantCulture);
            var s = cell.GetFormattedString();
            return s == "0" && cell.HasFormula && cell.FormulaA1.Contains("HYPERLINK", StringComparison.OrdinalIgnoreCase) ? "Open sheet" : s;
        }
        catch { return ""; }
    }

    static string? FillOf(IXLCell cell)
    {
        var f = cell.Style.Fill;
        if (f.PatternType is XLFillPatternValues.None) return null;
        var c = f.BackgroundColor;
        if (Same(c, Wb.Band)) return "band";
        if (Same(c, Wb.Head)) return "head";
        if (Same(c, Wb.Input)) return "input";
        if (Same(c, Wb.CalcFill)) return "calc";
        if (Same(c, Wb.Good)) return "good";
        if (Same(c, Wb.Warn)) return "warn";
        if (Same(c, Wb.Bad)) return "bad";
        return null;
    }

    static bool Same(XLColor a, XLColor b)
    {
        try { return a.Color.ToArgb() == b.Color.ToArgb(); }
        catch { return false; }
    }

    /// <summary>The grid under a tall header row (the ones <see cref="Wb.Grid"/> writes). Data rows are the 18-point rows under it.</summary>
    public static (int? First, int? Last) FindGrid(IXLWorksheet ws)
    {
        var used = ws.RangeUsed();
        if (used is null) return (null, null);
        var last = Math.Min(used.LastRow().RowNumber(), 500);
        int? header = null;
        for (var r = 1; r <= last; r++)
        {
            if (ws.Row(r).Height < 30) continue;
            var heads = 0;
            var cols = Math.Min(used.LastColumn().ColumnNumber(), 40);
            for (var c = 1; c <= cols; c++)
                if (ws.Cell(r, c).Style.Font.Bold && Same(ws.Cell(r, c).Style.Fill.BackgroundColor, Wb.Head)) heads++;
            if (heads >= 4) { header = r; break; }
        }
        if (header is null) return (null, null);
        var first = header.Value + 1;
        var end = first - 1;
        for (var r = first; r <= last; r++)
        {
            var h = ws.Row(r).Height;
            if (h >= 16 && h <= 24) end = r;
            else break;
        }
        return end >= first ? (first, end) : (null, null);
    }

    static void AddRow(IXLWorksheet ws, int source)
    {
        ws.Row(source).InsertRowsBelow(1);
        var src = ws.Row(source);
        var dst = ws.Row(source + 1);
        dst.Height = src.Height > 0 ? src.Height : 18;
        var cols = ws.LastColumnUsed()?.ColumnNumber() ?? 1;
        for (var c = 1; c <= cols; c++)
        {
            var from = src.Cell(c);
            var to = dst.Cell(c);
            to.Style = from.Style;
            if (from.HasFormula) to.FormulaA1 = Shift(from.FormulaA1, source, source + 1);
            else to.Clear(XLClearOptions.Contents);
        }
        ExtendRanges(ws, source, source + 1);
        ExtendValidation(ws, source, source + 1, cols);
    }

    static void ExtendRanges(IXLWorksheet ws, int oldLast, int newLast)
    {
        foreach (var cell in ws.CellsUsed(c => c.HasFormula && c.Address.RowNumber != newLast))
        {
            var next = Regex.Replace(cell.FormulaA1, @"(\$?[A-Z]{1,3}\$?\d+:\$?[A-Z]{1,3}\$?)(\d+)", m =>
            {
                if (!int.TryParse(m.Groups[2].Value, out var end) || end != oldLast) return m.Value;
                return m.Groups[1].Value + newLast;
            }, RegexOptions.IgnoreCase);
            if (next != cell.FormulaA1) cell.FormulaA1 = next;
        }
    }

    static void ExtendValidation(IXLWorksheet ws, int source, int added, int cols)
    {
        foreach (var dv in ws.DataValidations)
        {
            var ranges = dv.Ranges.ToList();
            foreach (var range in ranges)
            {
                if (source < range.FirstRow().RowNumber() || source > range.LastRow().RowNumber()) continue;
                var left = range.FirstColumn().ColumnNumber();
                var right = Math.Min(range.LastColumn().ColumnNumber(), cols);
                dv.AddRange(ws.Range(added, left, added, right));
            }
        }
    }

    static string Shift(string formula, int from, int to) =>
        Regex.Replace(formula, @"(?<![A-Z])(\$?)([A-Z]{1,3})(\$?)(\d+)", m =>
        {
            if (m.Groups[3].Value == "$") return m.Value;
            if (!int.TryParse(m.Groups[4].Value, out var row) || row != from) return m.Value;
            return m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value + to;
        }, RegexOptions.IgnoreCase);

    static void Write(IXLCell cell, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) { cell.Clear(XLClearOptions.Contents); return; }
        var raw = value.Trim();
        var (_, min, max) = RuleFor(Rules(cell.Worksheet), cell);
        if (min is not null && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var whole))
        {
            cell.Value = whole;
            return;
        }
        var fmt = cell.Style.DateFormat.Format ?? "";
        if (fmt.Contains('y', StringComparison.OrdinalIgnoreCase) && TryDate(raw, out var dt))
        {
            cell.Value = dt;
            cell.Style.DateFormat.Format = "mm/dd/yyyy";
            return;
        }
        if (LooksLikeNumber(raw) && decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var n))
        {
            cell.Value = (double)n;
            return;
        }
        cell.Value = raw;
        _ = max;
    }

    static bool LooksLikeNumber(string s) =>
        Regex.IsMatch(s, @"^-?\d+(\.\d+)?$") && !(s.Length > 1 && s[0] == '0' && s[1] != '.');

    public static bool TryDate(string s, out DateTime dt)
    {
        var styles = DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeLocal;
        if (DateTime.TryParseExact(s, ["yyyy-MM-dd", "MM/dd/yyyy", "M/d/yyyy"], CultureInfo.InvariantCulture, styles, out dt)) return true;
        return DateTime.TryParse(s, CultureInfo.GetCultureInfo("en-US"), styles, out dt);
    }

    sealed record Rule(IXLRange Range, string[]? Options, int? Min, int? Max);

    static List<Rule> Rules(IXLWorksheet ws)
    {
        var list = new List<Rule>();
        foreach (var dv in ws.DataValidations)
        {
            string[]? opts = null;
            int? min = null, max = null;
            if (dv.AllowedValues == XLAllowedValues.List)
            {
                var v = (dv.Value ?? "").Trim().Trim('"');
                opts = v.Split(',', StringSplitOptions.TrimEntries);
            }
            else if (dv.AllowedValues == XLAllowedValues.WholeNumber && dv.Operator == XLOperator.Between)
            {
                if (int.TryParse(dv.MinValue, out var lo)) min = lo;
                if (int.TryParse(dv.MaxValue, out var hi)) max = hi;
            }
            foreach (var range in dv.Ranges) list.Add(new Rule(range, opts, min, max));
        }
        return list;
    }

    static (string[]? Options, int? Min, int? Max) RuleFor(List<Rule> rules, IXLCell cell)
    {
        foreach (var r in rules)
        {
            if (cell.Address.RowNumber < r.Range.FirstRow().RowNumber() || cell.Address.RowNumber > r.Range.LastRow().RowNumber()) continue;
            if (cell.Address.ColumnNumber < r.Range.FirstColumn().ColumnNumber() || cell.Address.ColumnNumber > r.Range.LastColumn().ColumnNumber()) continue;
            return (r.Options, r.Min, r.Max);
        }
        return (null, null, null);
    }

    static HashSet<(int R, int C)> Covered(IXLWorksheet ws, int lastRow, int lastCol)
    {
        var skip = new HashSet<(int, int)>();
        foreach (var m in ws.MergedRanges)
        {
            var r1 = m.FirstRow().RowNumber();
            var c1 = m.FirstColumn().ColumnNumber();
            var r2 = Math.Min(m.LastRow().RowNumber(), lastRow);
            var c2 = Math.Min(m.LastColumn().ColumnNumber(), lastCol);
            for (var r = r1; r <= r2; r++)
                for (var c = c1; c <= c2; c++)
                    if (r != r1 || c != c1) skip.Add((r, c));
        }
        return skip;
    }

    static (int ColSpan, int RowSpan) Merge(IXLWorksheet ws, int row, int col, int lastRow, int lastCol)
    {
        var m = ws.MergedRanges.FirstOrDefault(x => x.FirstRow().RowNumber() == row && x.FirstColumn().ColumnNumber() == col);
        if (m is null) return (1, 1);
        return (Math.Min(m.LastColumn().ColumnNumber(), lastCol) - col + 1, Math.Min(m.LastRow().RowNumber(), lastRow) - row + 1);
    }

    static void Unprotect(IXLWorksheet ws)
    {
        if (ws.IsProtected) ws.Unprotect();
    }

    static void TryRecalc(XLWorkbook wb)
    {
        try { wb.RecalculateAllFormulas(); }
        catch { /* a formula the workbook can't work out stays blank; the typed cells are still kept */ }
    }

    /// <summary>Writes the record's own header fields back into the matching label on every sheet, so the form and the record stay together.</summary>
    public static byte[] PatchLabels(byte[] xlsx, IReadOnlyList<(string Label, string? Value)> fields)
    {
        using var wb = new XLWorkbook(new MemoryStream(xlsx));
        foreach (var ws in wb.Worksheets)
        {
            Unprotect(ws);
            foreach (var (label, value) in fields)
            {
                var cell = InputAfter(ws, label);
                if (cell is null) continue;
                Write(cell, value);
            }
        }
        TryRecalc(wb);
        foreach (var ws in wb.Worksheets) Wb.Lock(ws);
        return Wb.Bytes(wb);
    }

    /// <summary>The cover index status follows the elements marked done on the record. N/A and In progress are left as they are.</summary>
    public static byte[] PatchIndex(byte[] xlsx, IReadOnlySet<string> done)
    {
        using var wb = new XLWorkbook(new MemoryStream(xlsx));
        var ws = wb.Worksheets.FirstOrDefault(s => s.Name.StartsWith("00", StringComparison.Ordinal));
        if (ws is null) return xlsx;
        Unprotect(ws);
        var (first, last) = FindGrid(ws);
        if (first is null || last is null) return xlsx;
        var i = 0;
        for (var r = first.Value; r <= last.Value && i < PlanningRules.Elements.Length; r++, i++)
        {
            var cell = ws.Cell(r, 4);
            if (cell.HasFormula || cell.Style.Protection.Locked) continue;
            var key = PlanningRules.Elements[i].Key;
            if (done.Contains(key)) cell.Value = "Complete";
            else if (cell.GetString().Trim().Equals("Complete", StringComparison.OrdinalIgnoreCase)) cell.Value = "Open";
        }
        TryRecalc(wb);
        foreach (var s in wb.Worksheets) Wb.Lock(s);
        return Wb.Bytes(wb);
    }

    static IXLCell? InputAfter(IXLWorksheet ws, string label)
    {
        var used = ws.RangeUsed();
        if (used is null) return null;
        var lastRow = Math.Min(used.LastRow().RowNumber(), 80);
        var lastCol = Math.Min(used.LastColumn().ColumnNumber(), 20);
        for (var r = 1; r <= lastRow; r++)
            for (var c = 1; c <= lastCol; c++)
            {
                var cell = ws.Cell(r, c);
                if (cell.HasFormula || !cell.Style.Font.Bold) continue;
                if (!cell.GetString().Trim().Equals(label, StringComparison.Ordinal)) continue;
                var merge = ws.MergedRanges.FirstOrDefault(m => m.FirstRow().RowNumber() <= r && m.LastRow().RowNumber() >= r && m.FirstColumn().ColumnNumber() <= c && m.LastColumn().ColumnNumber() >= c);
                for (var k = (merge?.LastColumn().ColumnNumber() ?? c) + 1; k <= lastCol; k++)
                {
                    var next = ws.Cell(r, k);
                    if (next.Style.Font.Bold && !string.IsNullOrWhiteSpace(next.GetString())) break;
                    if (!next.Style.Protection.Locked && !next.HasFormula) return next;
                }
            }
        return null;
    }

    public static string CellText(byte[] xlsx, string sheet, int row, int col)
    {
        using var wb = new XLWorkbook(new MemoryStream(xlsx));
        TryRecalc(wb);
        var ws = wb.Worksheet(sheet);
        return Text(ws.Cell(row, col));
    }
}
