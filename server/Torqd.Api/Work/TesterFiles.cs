using System.Globalization;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;

namespace Torqd.Api.Work;

/// <summary>How a work order's tester files are read. Blank values mean the defaults (the first column that looks like a result; Sequfloh's pass words).</summary>
public record TestColumnMap(string? ResultColumn, List<string>? PassValues, List<string>? ValueColumns, string? BatchColumn, string? DateColumn);
public record TestKeyValue(string Column, decimal Min, decimal Average, decimal Max, int Count);
public record TestRead(int? Tested, int? Passed, int? Failed, List<TestKeyValue> KeyValues, string? Batch, DateOnly? TestDate);

/// <summary>
/// Reads a tester result file the way Sequfloh did: a CSV or XLSX has one row per tested part and a result column; each row with a result counts as tested,
/// and rows whose result is a pass word count as passed. PDF and TXT files are kept without counts. Nothing is guessed: no result column means no counts.
/// </summary>
public static class TesterFiles
{
    public static readonly string[] Allowed = [".csv", ".xlsx", ".pdf", ".txt"];
    public const long MaxFile = 25 * 1024 * 1024;
    public static readonly string[] DefaultPassValues = ["PASS", "PASSED", "P", "OK", "GOOD", "TRUE", "1"];

    public static TestColumnMap Map(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new(null, null, null, null, null);
        try { return JsonSerializer.Deserialize<TestColumnMap>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? new(null, null, null, null, null); }
        catch (JsonException) { return new(null, null, null, null, null); }
    }

    /// <summary>The header and rows of a CSV or XLSX file; null for other files or an empty one.</summary>
    public static (List<string> Headers, List<string[]> Rows)? ReadTable(byte[] bytes, string fileName)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        List<string[]> all;
        if (ext == ".csv")
        {
            var text = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, true).ReadToEnd();
            all = ParseCsv(text).Where(r => r.Any(c => c.Trim().Length > 0)).ToList();
        }
        else if (ext == ".xlsx")
        {
            using var wb = new XLWorkbook(new MemoryStream(bytes));
            var used = wb.Worksheets.First().RangeUsed();
            if (used is null) return null;
            var cols = used.ColumnCount();
            all = used.RowsUsed().Select(r => Enumerable.Range(1, cols).Select(c => r.Cell(c).GetFormattedString().Trim()).ToArray()).ToList();
        }
        else return null;
        return all.Count == 0 ? null : (all[0].Select(h => h.Trim()).ToList(), all.Skip(1).ToList());
    }

    static List<string[]> ParseCsv(string text)
    {
        var first = text.Split('\n', 2)[0];
        var delim = new[] { ',', ';', '\t', '|' }.OrderByDescending(d => first.Count(c => c == d)).First();
        var rows = new List<string[]>(); var row = new List<string>(); var field = new StringBuilder(); var quoted = false;
        if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];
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
            if (c == '"' && field.Length == 0) quoted = true;
            else if (c == delim) { row.Add(field.ToString()); field.Clear(); }
            else if (c == '\r') { }
            else if (c == '\n') { row.Add(field.ToString()); field.Clear(); rows.Add([.. row]); row.Clear(); }
            else field.Append(c);
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add([.. row]); }
        return rows;
    }

    static int Col(List<string> headers, string? name) => name is null ? -1 : headers.FindIndex(h => string.Equals(h, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The result column: the mapped one, else the first header that looks like a result.</summary>
    static int ResultCol(List<string> headers, TestColumnMap map)
    {
        var i = Col(headers, map.ResultColumn);
        if (i >= 0) return i;
        if (map.ResultColumn is not null) return -1;
        foreach (var w in new[] { "result", "pass/fail", "outcome", "status", "verdict", "pass" })
            if ((i = headers.FindIndex(h => h.Contains(w, StringComparison.OrdinalIgnoreCase))) >= 0) return i;
        return -1;
    }

    /// <summary>Counts tested, passed and failed rows and summarises the chosen value columns.</summary>
    public static TestRead Parse(byte[] bytes, string fileName, TestColumnMap map)
    {
        if (ReadTable(bytes, fileName) is not { } table) return new(null, null, null, [], null, null);
        var rc = ResultCol(table.Headers, map);
        if (rc < 0) return new(null, null, null, [], null, null);
        var pass = (map.PassValues is { Count: > 0 } pv ? pv : [.. DefaultPassValues]).Select(v => v.Trim().ToUpperInvariant()).ToHashSet();
        int tested = 0, passed = 0;
        foreach (var row in table.Rows)
        {
            var v = rc < row.Length ? row[rc].Trim() : "";
            if (v.Length == 0) continue;
            tested++;
            if (pass.Contains(v.ToUpperInvariant())) passed++;
        }
        var kv = new List<TestKeyValue>();
        foreach (var name in map.ValueColumns ?? [])
        {
            var c = Col(table.Headers, name);
            if (c < 0) continue;
            var nums = table.Rows.Select(r => c < r.Length && decimal.TryParse(r[c], NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : (decimal?)null)
                .Where(d => d is not null).Select(d => d!.Value).ToList();
            if (nums.Count > 0) kv.Add(new(table.Headers[c], nums.Min(), Math.Round(nums.Average(), 4), nums.Max(), nums.Count));
        }
        string? batch = null; DateOnly? date = null;
        if (Col(table.Headers, map.BatchColumn) is var bc and >= 0)
            batch = table.Rows.Select(r => bc < r.Length ? r[bc].Trim() : "").FirstOrDefault(v => v.Length > 0) is { } b ? b[..Math.Min(b.Length, 100)] : null;
        if (Col(table.Headers, map.DateColumn) is var dc and >= 0)
            foreach (var r in table.Rows)
                if (dc < r.Length && DateTime.TryParse(r[dc], CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)) { date = DateOnly.FromDateTime(dt); break; }
        return new(tested, passed, tested - passed, kv, batch, date);
    }
}
