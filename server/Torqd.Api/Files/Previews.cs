using System.Text;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace Torqd.Api.Files;

/// <summary>Read-only previews. Full-fidelity editing happens in the document server once it's set up.</summary>
public static class Previews
{
    public const int MaxRows = 200;
    public const int MaxCols = 40;
    public const long MaxBytes = 25 * 1024 * 1024;

    public record Sheet(string Name, List<List<string>> Rows, bool Truncated);

    /// <summary>RFC 4180 CSV: quoted fields, doubled quotes, commas and line breaks inside quotes.</summary>
    public static List<List<string>> ParseCsv(string text, int maxRows, out bool truncated)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        truncated = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else field.Append(c);
                continue;
            }
            switch (c)
            {
                case '"' when field.Length == 0: quoted = true; break;
                case ',': row.Add(field.ToString()); field.Clear(); break;
                case '\r': break;
                case '\n':
                    row.Add(field.ToString()); field.Clear();
                    rows.Add(row); row = new List<string>();
                    if (rows.Count >= maxRows) { truncated = i + 1 < text.Length; return rows; }
                    break;
                default: field.Append(c); break;
            }
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add(row); }
        return rows;
    }

    public static List<Sheet> Csv(Stream s)
    {
        using var reader = new StreamReader(s, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var rows = ParseCsv(reader.ReadToEnd(), MaxRows, out var truncated);
        return [new Sheet("CSV", rows.Select(r => r.Take(MaxCols).ToList()).ToList(), truncated)];
    }

    public static List<Sheet> Excel(Stream s)
    {
        using var wb = new XLWorkbook(s);
        var sheets = new List<Sheet>();
        foreach (var ws in wb.Worksheets)
        {
            var used = ws.RangeUsed();
            var rows = new List<List<string>>();
            var truncated = false;
            if (used != null)
            {
                var lastCol = Math.Min(used.LastColumn().ColumnNumber(), MaxCols);
                foreach (var r in ws.Rows(1, used.LastRow().RowNumber()))
                {
                    if (rows.Count >= MaxRows) { truncated = true; break; }
                    var cells = new List<string>();
                    for (var c = 1; c <= lastCol; c++)
                    {
                        var cell = r.Cell(c);
                        string v;
                        // Formulas show the value Excel last saved; if the file never stored one, work it out for the preview only.
                        try
                        {
                            v = cell.HasFormula ? cell.CachedValue.ToString() : cell.GetFormattedString();
                            if (cell.HasFormula && v.Length == 0) v = cell.Value.ToString();
                        }
                        catch { v = cell.CachedValue.ToString(); }
                        cells.Add(v);
                    }
                    rows.Add(cells);
                }
            }
            sheets.Add(new Sheet(ws.Name, rows, truncated));
        }
        return sheets;
    }

    public static List<string> Word(Stream s)
    {
        using var doc = WordprocessingDocument.Open(s, false);
        var body = doc.MainDocumentPart?.Document?.Body;
        if (body == null) return [];
        return body.Descendants<W.Paragraph>().Select(p => p.InnerText).Take(2000).ToList();
    }
}
