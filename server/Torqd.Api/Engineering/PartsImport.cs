using System.Text;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Torqd.Api.Files;

namespace Torqd.Api.Engineering;

/// <summary>Reads a parts file (Excel or CSV): finds the header row and the columns it knows by their header words.</summary>
public static class PartsImport
{
    public const int MaxRows = 10000;

    public static readonly (string Key, string Label, string[] Words)[] Fields =
    [
        ("partNumber", "Part number", ["part number", "part no", "part #", "part#", "partnumber", "part num", "pn", "p/n", "part"]),
        ("description", "Description", ["description", "desc", "part description", "part name", "name"]),
        ("drawingNumber", "Drawing number", ["drawing number", "drawing no", "drawing #", "drawing#", "drawing num", "dwg number", "dwg no", "dwg #", "dwg#", "drawing", "dwg"]),
        ("customer", "Customer", ["customer", "customer name"]),
        ("notes", "Notes", ["notes", "note", "comments", "comment"]),
    ];

    public static string Norm(string s) => Regex.Replace(s.Trim().ToLowerInvariant().Replace('_', ' ').Replace('.', ' ').Replace(':', ' '), @"\s+", " ").Trim();

    public record Table(List<List<string>> Rows);

    public static Table Read(Stream s, string fileName)
    {
        var ext = FileNames.Extension(fileName);
        if (ext is "xlsx" or "xlsm")
        {
            using var wb = new XLWorkbook(s);
            var ws = wb.Worksheets.First();
            var used = ws.RangeUsed();
            var rows = new List<List<string>>();
            if (used is null) return new Table(rows);
            var lastCol = Math.Min(used.LastColumn().ColumnNumber(), 60);
            foreach (var r in ws.Rows(1, Math.Min(used.LastRow().RowNumber(), MaxRows + 20)))
            {
                var cells = new List<string>();
                for (var c = 1; c <= lastCol; c++)
                {
                    var cell = r.Cell(c);
                    string v;
                    try { v = cell.HasFormula ? cell.CachedValue.ToString() : cell.GetFormattedString(); }
                    catch { v = cell.CachedValue.ToString(); }
                    cells.Add(v);
                }
                rows.Add(cells);
            }
            return new Table(rows);
        }
        if (ext == "csv")
        {
            using var reader = new StreamReader(s, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return new Table(Previews.ParseCsv(reader.ReadToEnd(), MaxRows + 20, out _));
        }
        throw new InvalidDataException("Use an Excel (.xlsx) or CSV file.");
    }

    /// <summary>The header row (within the first 10 rows) and the column index of each field it found. Exact header words win over partial ones.</summary>
    public static (int HeaderRow, Dictionary<string, int> Columns, Dictionary<string, string> Headers) Detect(Table t)
    {
        for (var i = 0; i < Math.Min(10, t.Rows.Count); i++)
        {
            var headers = t.Rows[i].Select(Norm).ToList();
            var cols = new Dictionary<string, int>();
            var used = new HashSet<int>();
            foreach (var (key, _, words) in Fields)
            {
                var idx = -1;
                for (var c = 0; c < headers.Count && idx < 0; c++) if (!used.Contains(c) && words.Contains(headers[c])) idx = c;
                if (idx >= 0) { cols[key] = idx; used.Add(idx); }
            }
            if (cols.ContainsKey("partNumber"))
                return (i, cols, cols.ToDictionary(c => c.Key, c => t.Rows[i][c.Value].Trim()));
        }
        return (-1, new(), new());
    }
}

public static class DrawingKeys
{
    /// <summary>How drawing numbers are compared: trimmed and case-insensitive, nothing else. No characters are stripped and nothing is guessed.</summary>
    public static string Key(string? number) => (number ?? "").Trim().ToUpperInvariant();
}
