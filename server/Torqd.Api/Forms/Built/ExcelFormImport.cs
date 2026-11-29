using System.Text.RegularExpressions;
using ClosedXML.Excel;

namespace Torqd.Api.Forms.Built;

/// <summary>
/// A basic converter from an Excel form to a built-form draft. Each worksheet becomes a section; a row of three or more headings becomes
/// a table (with the labels written down its first column kept as fixed rows); a label next to an empty cell becomes a field; a long
/// sentence on its own becomes an instruction. Only the sheet's own words are used. Values typed into the sheet are not copied, so every
/// field and table starts blank. The result is a draft to check and finish in the designer.
/// </summary>
public static class ExcelFormImport
{
    const int MaxSheets = 20, MaxRowsScanned = 400, MaxColsScanned = 40, MaxFields = 300;

    public static FormDefinition Convert(Stream xlsx)
    {
        using var wb = new XLWorkbook(xlsx);
        var def = new FormDefinition { SchemaVersion = 2 };
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var ws in wb.Worksheets.Where(w => w.Visibility == XLWorksheetVisibility.Visible).Take(MaxSheets))
        {
            var used = ws.RangeUsed();
            if (used is null) continue;
            var sec = new FormSection { Key = Unique(keys, "sec_" + Slug(ws.Name)), Title = Short(ws.Name, 120), Columns = 2 };
            var before = def.Fields.Count + def.Tables.Count;
            var lastRow = Math.Min(used.LastRow().RowNumber(), MaxRowsScanned);
            var lastCol = Math.Min(used.LastColumn().ColumnNumber(), MaxColsScanned);
            var r = used.FirstRow().RowNumber();
            while (r <= lastRow && def.Fields.Count < MaxFields)
            {
                var cells = Enumerable.Range(1, lastCol).Select(c => (Col: c, Text: Text(ws.Cell(r, c)))).Where(x => x.Text.Length > 0).ToList();
                if (cells.Count == 0) { r++; continue; }
                if (cells.Count >= 3 && cells.All(x => !IsNumber(x.Text)))
                {
                    // A heading row: the rows below up to the next blank row belong to the table.
                    var t = new FormTable { Key = Unique(keys, "tbl_" + Slug(cells[0].Text)), Title = Short(string.Join(" / ", cells.Take(3).Select(x => x.Text)), 120), Section = sec.Key };
                    var colKeys = new HashSet<string>(StringComparer.Ordinal);
                    var first = cells[0].Col;
                    var labels = new List<string>();
                    var end = r + 1;
                    while (end <= lastRow && Enumerable.Range(1, lastCol).Any(c => Text(ws.Cell(end, c)).Length > 0)) end++;
                    for (var rr = r + 1; rr < end; rr++)
                    {
                        var label = Text(ws.Cell(rr, first));
                        var rest = cells.Skip(1).Any(x => Text(ws.Cell(rr, x.Col)).Length > 0);
                        if (label.Length > 0 && !IsNumber(label) && !rest) labels.Add(Short(label, 200)); else { labels.Clear(); break; }
                    }
                    var useLabels = labels.Count > 0 && labels.Count == end - r - 1;
                    foreach (var (col, text) in useLabels ? cells.Skip(1) : cells)
                        t.Columns.Add(new FormField { Key = Unique(colKeys, Slug(text)), Label = Short(text, 200), Type = TypeFor(text) });
                    if (t.Columns.Count == 0) { r = end; continue; }
                    if (useLabels) t.FixedRows = labels.Take(500).ToList(); else { t.MinRows = 0; t.MaxRows = 500; }
                    def.Tables.Add(t);
                    r = end;
                    continue;
                }
                var labelCol = -1;
                foreach (var (col, text) in cells)
                {
                    if (def.Fields.Count >= MaxFields) break;
                    var next = Text(ws.Cell(r, col + 1));
                    // The cell right after a label holds that label's filled-in value, which is never copied.
                    if (IsNumber(text) || col == labelCol + 1) continue;
                    labelCol = text.EndsWith(':') || next.Length == 0 ? col : -1;
                    if (text.Length > 80 && cells.Count == 1)
                        def.Fields.Add(new FormField { Key = Unique(keys, "note_" + Slug(text)), Label = Short(text, 2000), Type = "instruction", Section = sec.Key, Width = 12 });
                    else if (next.Length == 0 || text.EndsWith(':'))
                        def.Fields.Add(new FormField { Key = Unique(keys, Slug(text)), Label = Short(text.TrimEnd(':', ' '), 200), Type = TypeFor(text), Section = sec.Key });
                }
                r++;
            }
            if (def.Fields.Count + def.Tables.Count > before) def.Sections.Add(sec);
        }
        if (def.Fields.Count == 0 && def.Tables.Count == 0) throw new FormulaException("No labels or table headings were found in that workbook.");
        // Round-trip through the parser so the draft passes the same checks as one made in the designer.
        return FormDefinitions.Parse(FormDefinitions.Serialize(def));
    }

    static string Text(IXLCell c)
    {
        var v = c.HasFormula ? "" : c.GetFormattedString();
        return Regex.Replace(v, @"\s+", " ").Trim();
    }

    static bool IsNumber(string s) => decimal.TryParse(s.Replace(",", "").TrimEnd('%'), out _);

    static string TypeFor(string label)
    {
        var l = label.ToLowerInvariant();
        if (Regex.IsMatch(l, @"\bdate\b")) return "date";
        if (Regex.IsMatch(l, @"\b(qty|quantity|count)\b")) return "number";
        return "text";
    }

    static string Slug(string s)
    {
        var k = Regex.Replace(s.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_');
        if (k.Length == 0) k = "field";
        if (!char.IsLetter(k[0])) k = "f_" + k;
        return k.Length > 40 ? k[..40].TrimEnd('_') : k;
    }

    static string Unique(HashSet<string> used, string key)
    {
        var k = key; var n = 2;
        while (!used.Add(k)) k = $"{key}_{n++}";
        return k;
    }

    static string Short(string s, int max) => s.Length <= max ? s : s[..max];
}
