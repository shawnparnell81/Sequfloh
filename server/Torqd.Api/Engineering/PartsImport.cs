using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Torqd.Api.Files;

namespace Torqd.Api.Engineering;

/// <summary>
/// The part's other numbers and details, carried over from QualGuard IQ's part attributes with the same labels and column words.
/// They are kept together as JSON on the part, exactly as written; a blank cell is not stored.
/// </summary>
public static class PartNumbers
{
    /// <summary>One number or detail of a part. Max is QualGuard IQ's length; Types and NotTypes are the product lines it is shown for (by QualGuard's
    /// family codes, matched to the line name); MatchKey false means it is never taken as the part's number on an order (the LINYI supplier number).</summary>
    /// <summary>Customer: the customer whose own number this is, as offered when that customer isn't on the list yet (never added by itself).
    /// Which customers a filled-in number tags is kept on the customer list (each customer's number fields), where Admin can change it.</summary>
    public sealed record Def(string Key, string Label, string[] Words, int Max = 100, string[]? Types = null, string[]? NotTypes = null, bool MatchKey = true, string? Customer = null);

    static readonly string[] FuelPump = ["FUEL_PUMP"];
    static readonly string[] FuelPumpAndInjector = ["FUEL_PUMP", "FUEL_INJECTOR"];

    public static readonly Def[] All =
    [
        new("orNumber", "OR #", ["or pn", "or #", "or#", "or no", "or number", "or part number", "or part #", "oreilly", "oreillys", "oreilly #", "oreilly pn", "oreilly part number", "oreillys #", "oreillys pn", "oreillys part number", "o'reilly pn", "o'reilly #", "o'reilly part number"], Customer: "O'Reilly Auto Parts"),
        new("nissanVa", "Nissan VA #", ["nissan va", "nissan va #", "nissan va no", "nissan va number", "nissan va part number", "nissan pn", "nissan #", "nissan no", "nissan number", "nissan part number", "nissan part #", "nissan"], NotTypes: FuelPump, Customer: "Nissan"),
        new("napaUs", "NAPA US #", ["napa us", "napa us #", "napa us no", "napa us number", "napa usa", "napa us pn"], NotTypes: FuelPump, Customer: "NAPA US"),
        new("napaCa", "NAPA CA #", ["napa ca", "napa ca #", "napa ca no", "napa ca number", "napa canada", "napa ca pn"], NotTypes: FuelPump, Customer: "NAPA CA"),
        new("linyiPn", "LINYI PN", ["linyi pn", "linyi", "linyi #", "linyi part number", "linyi part #"], MatchKey: false),
        new("keyApplication", "Key Application", ["key application", "key applications", "key app", "application", "applications"], 1000, NotTypes: FuelPump, MatchKey: false),
        new("position", "Position", ["position", "pos", "location on vehicle", "mounting position"], NotTypes: FuelPump, MatchKey: false),
        new("napaPn", "NAPA PN", ["napa pn"], Types: FuelPump, Customer: "NAPA"),
        new("dmaPn", "DMA PN", ["dma pn"], Types: FuelPump),
        new("cross", "Cross", ["cross"], Types: FuelPump),
        new("jhPn", "JH PN", ["jh pn"], Types: FuelPumpAndInjector),
        new("boxSize", "Individual Box Size", ["individual box size"], Types: FuelPump, MatchKey: false),
    ];

    /// <summary>QualGuard's family code for a line name: upper case, spaces as underscores (Fuel Pump → FUEL_PUMP).</summary>
    static string Code(string? lineName) => PartsImport.LineKey(lineName).Replace(' ', '_');

    /// <summary>True when the field is shown for parts of this line, as QualGuard IQ decides it from the product family.</summary>
    public static bool AppliesTo(Def d, string? lineName)
    {
        var code = Code(lineName);
        return (d.Types is not { Length: > 0 } || d.Types.Contains(code)) && !(d.NotTypes is { } n && n.Contains(code));
    }

    /// <summary>Checks and trims edited values: an unknown key or a value over its length is refused; a blank value is removed.</summary>
    public static (Dictionary<string, string> Values, string? Error) Clean(IDictionary<string, string?> values)
    {
        var kept = new Dictionary<string, string>();
        foreach (var (k, v) in values)
        {
            var d = All.FirstOrDefault(a => a.Key == k);
            if (d is null) return ([], $"\"{k}\" is not a part number field.");
            var t = v?.Trim() ?? "";
            if (t.Length == 0) continue;
            if (t.Length > d.Max) return ([], $"{d.Label} can be at most {d.Max} characters.");
            kept[k] = t;
        }
        return (kept, null);
    }

    /// <summary>
    /// The part's own spelling of the requested number when it is one of the part's numbers (part number, drawing number, UPC, or OR #, NAPA, Nissan VA,
    /// DMA, Cross or JH PN), compared trimmed and without regard to case; otherwise null. A "/" placeholder never matches. As QualGuard IQ does it.
    /// </summary>
    public static string? NumberOnPart(Domain.Part p, string? requested)
    {
        var want = requested?.Trim();
        if (string.IsNullOrEmpty(want) || want == "/") return null;
        var a = Read(p.Attributes);
        var all = new[] { p.PartNumber, p.DrawingNumber, p.Upc }.Concat(All.Where(d => d.MatchKey).Select(d => a.GetValueOrDefault(d.Key)));
        return all.Select(v => v?.Trim()).FirstOrDefault(v => !string.IsNullOrEmpty(v) && string.Equals(v, want, StringComparison.OrdinalIgnoreCase));
    }

    public static Dictionary<string, string> Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? []; } catch (JsonException) { return []; }
    }

    /// <summary>The values as JSON in the order of <see cref="All"/>, or null when every value is blank.</summary>
    public static string? Write(IReadOnlyDictionary<string, string> values)
    {
        var kept = All.Where(a => values.TryGetValue(a.Key, out var v) && !string.IsNullOrWhiteSpace(v)).ToDictionary(a => a.Key, a => values[a.Key].Trim());
        return kept.Count == 0 ? null : JsonSerializer.Serialize(kept);
    }

    /// <summary>Label and value of each number the part has, in the usual order.</summary>
    public static List<object> View(string? json)
    {
        var v = Read(json);
        return All.Where(a => v.ContainsKey(a.Key)).Select(a => (object)new { key = a.Key, label = a.Label, value = v[a.Key] }).ToList();
    }
}

/// <summary>Reads a parts file (Excel or CSV): finds the header row and the columns it knows by their header words.</summary>
public static class PartsImport
{
    public const int MaxRows = 10000;
    /// <summary>A workbook imported tab by tab can hold more rows in all.</summary>
    public const int MaxRowsAllTabs = 50000;

    public static readonly (string Key, string Label, string[] Words)[] Fields =
    [
        ("partNumber", "Part number", ["part number", "part no", "part #", "part#", "partnumber", "part num", "pn", "p/n", "part"]),
        ("description", "Description", ["description", "desc", "part description", "part name", "name"]),
        ("drawingNumber", "Drawing number", ["drawing number", "drawing no", "drawing #", "drawing#", "drawing num", "dwg number", "dwg no", "dwg #", "dwg#", "drawing", "dwg"]),
        ("upc", "UPC", ["upc", "upc code", "upc / barcode", "upc barcode", "barcode", "bar code", "ean", "gtin", "upc-a", "ean-13"]),
        ("customer", "Customer", ["customer", "customer name"]),
        ("brand", "Brand", ["brand", "brand name", "brands"]),
        ("notes", "Notes", ["notes", "note", "comments", "comment"]),
        .. PartNumbers.All.Select(a => ("n:" + a.Key, a.Label, a.Words)),
    ];

    /// <summary>For CSA parts only, the SENSEN # is the drawing number (Shawn, 11/29/2026); never for another product line.</summary>
    static readonly string[] SensenWords = ["sensen #", "sensen#", "sensen", "sensen no", "sensen number", "drawing number (sensen #)"];

    public static bool IsCsa(string? lineName) => LineKey(lineName) == "CSA";

    /// <summary>How a tab name is matched to a product line: spaces trimmed and collapsed, case ignored.</summary>
    public static string LineKey(string? s) => string.Join(' ', (s ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    /// <summary>Placeholders that mean "no value" in a part number cell, as QualGuard IQ treats them.</summary>
    static readonly HashSet<string> Placeholders = new(["/", "-", "--", "—", "N/A", "NA", "N.A.", "NONE", "TBD", "NULL", "."], StringComparer.OrdinalIgnoreCase);
    public static bool IsBlank(string? v) => string.IsNullOrWhiteSpace(v) || Placeholders.Contains(v.Trim());

    public static string Norm(string s) => Regex.Replace(s.Trim().ToLowerInvariant().Replace('_', ' ').Replace('.', ' ').Replace(':', ' '), @"\s+", " ").Trim();

    public record Table(List<List<string>> Rows);
    public record Sheet(string Name, Table Table);

    /// <summary>The first sheet of the file (a CSV is one sheet).</summary>
    public static Table Read(Stream s, string fileName) => ReadSheets(s, fileName, false)[0].Table;

    /// <summary>Every visible sheet with data (Excel), or the one sheet of a CSV. With allTabs false only the first sheet is read.</summary>
    public static List<Sheet> ReadSheets(Stream s, string fileName, bool allTabs)
    {
        var ext = FileNames.Extension(fileName);
        if (ext is "xlsx" or "xlsm")
        {
            using var wb = new XLWorkbook(s);
            var sheets = new List<Sheet>();
            foreach (var ws in allTabs ? wb.Worksheets.Where(w => w.Visibility == XLWorksheetVisibility.Visible) : wb.Worksheets.Take(1))
            {
                var used = ws.RangeUsed();
                var rows = new List<List<string>>();
                if (used is not null)
                {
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
                }
                if (allTabs && rows.Count == 0) continue;
                sheets.Add(new Sheet(ws.Name, new Table(rows)));
            }
            if (sheets.Count == 0) sheets.Add(new Sheet("", new Table([])));
            return sheets;
        }
        if (ext == "csv")
        {
            using var reader = new StreamReader(s, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return [new Sheet(Path.GetFileNameWithoutExtension(fileName), new Table(Previews.ParseCsv(reader.ReadToEnd(), MaxRows + 20, out _)))];
        }
        throw new InvalidDataException("Use an Excel (.xlsx) or CSV file.");
    }

    /// <summary>
    /// The header row (within the first 10 rows) and the column index of each field it found. Header words are tried in the order listed,
    /// so the closest name wins. For CSA (csa true) the SENSEN # column is the drawing number.
    /// </summary>
    public static (int HeaderRow, Dictionary<string, int> Columns, Dictionary<string, string> Headers) Detect(Table t, bool csa = false)
    {
        for (var i = 0; i < Math.Min(10, t.Rows.Count); i++)
        {
            var headers = t.Rows[i].Select(Norm).ToList();
            var cols = new Dictionary<string, int>();
            var used = new HashSet<int>();
            foreach (var (key, _, fieldWords) in Fields)
            {
                var words = key == "drawingNumber" && csa ? [.. SensenWords, .. fieldWords] : fieldWords;
                var idx = -1;
                foreach (var w in words)
                {
                    for (var c = 0; c < headers.Count && idx < 0; c++) if (!used.Contains(c) && headers[c] == w) idx = c;
                    if (idx >= 0) break;
                }
                if (idx >= 0) { cols[key] = idx; used.Add(idx); }
            }
            if (cols.ContainsKey("partNumber"))
                return (i, cols, cols.ToDictionary(c => c.Key, c => t.Rows[i][c.Value].Trim()));
        }
        return (-1, new(), new());
    }

    /// <summary>Headers in the header row that no field takes, so the person sees which columns are not imported.</summary>
    public static List<string> Unused(Table t, int headerRow, Dictionary<string, int> cols) =>
        headerRow < 0 ? [] : t.Rows[headerRow].Select((h, i) => (h: h.Trim(), i)).Where(x => x.h.Length > 0 && !cols.ContainsValue(x.i)).Select(x => x.h).ToList();
}

public static class DrawingKeys
{
    /// <summary>How drawing numbers are compared: trimmed and case-insensitive, nothing else. No characters are stripped and nothing is guessed.</summary>
    public static string Key(string? number) => (number ?? "").Trim().ToUpperInvariant();
}
