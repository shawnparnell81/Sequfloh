using System.Globalization;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Services;

namespace Torqd.Api.Forms.Built;

/// <summary>Excel downloads for built forms: one record (a sheet for the record and one per table), or every record of a form in one list.</summary>
public static class BuiltFormExport
{
    const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static void MapBuiltFormExport(this RouteGroupBuilder g)
    {
        g.MapGet("/entries/{id:guid}/xlsx", async (Guid id, TorqdDb db) =>
        {
            var e = await db.FormEntries.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (e is null) return Results.NotFound();
            var v = await db.FormDesignVersions.AsNoTracking().FirstAsync(x => x.Id == e.VersionId);
            var def = FormDefinitions.Parse(v.DefinitionJson);
            var values = BuiltFormEndpoints.Values(e);
            var signs = await db.FormEntrySignatures.AsNoTracking().Where(s => s.EntryId == id).OrderBy(s => s.SignedAt).ToListAsync();
            using var wb = new XLWorkbook();
            wb.Properties.Author = v.ApprovedByName; wb.Properties.Title = $"{e.RecordNo} - {v.Title}";
            var ws = wb.AddWorksheet("Record");
            var r = 1;
            void Pair(string label, object? value)
            {
                ws.Cell(r, 1).Value = label; ws.Cell(r, 1).Style.Font.Bold = true;
                SetCell(ws.Cell(r, 2), value); r++;
            }
            Pair("Document ID:", v.DocumentId); Pair("Rev:", v.Rev); Pair("Title:", v.Title); Pair("Date:", v.ReleasedAt.Date); Pair("Approved By:", v.ApprovedByName);
            Pair("Record No.", e.RecordNo); Pair("Status", e.Status); Pair("Reference", e.Reference);
            r++;
            var n = 0;
            foreach (var s in def.Sections.Where(s => s.Parent is null))
            {
                n++;
                ws.Cell(r, 1).Value = $"{n}.0 {s.Title}"; ws.Cell(r, 1).Style.Font.Bold = true; ws.Range(r, 1, r, 2).Style.Border.BottomBorder = XLBorderStyleValues.Thin; r++;
                foreach (var f in def.Fields.Where(f => f.Section == s.Key && f.Type != "instruction"))
                {
                    if (s.Repeatable) continue;
                    Pair(f.Label, Typed(f, values.GetValueOrDefault(f.Key)));
                }
                if (s.Repeatable) Pair(s.RepeatLabel ?? "Entries", $"{Rows(values.GetValueOrDefault(s.Key)).Count} (see the {Short(s.Title)} sheet)");
                foreach (var t in def.Tables.Where(t => t.Section == s.Key)) Pair(t.Title, $"see the {Short(t.Title)} sheet");
                foreach (var b in def.Signatures.Where(b => b.Section == s.Key))
                {
                    var sg = signs.FirstOrDefault(x => x.BlockKey == b.Key);
                    Pair(b.Label, sg is null ? null : $"{sg.SignedByName} · {DateFormats.DateTime(sg.SignedAt)} · {sg.Meaning}");
                }
                r++;
            }
            ws.Column(1).Width = 36; ws.Column(2).Width = 60; ws.Column(2).Style.Alignment.WrapText = true;
            DateFormats.Apply(ws);

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Record" };
            foreach (var t in def.Tables)
                Grid(wb, names, t.Title, (t.FixedRows is { Count: > 0 } ? [new FormField { Key = "__row", Label = "" }] : Array.Empty<FormField>()).Concat(t.Columns).ToList(),
                    Rows(values.GetValueOrDefault(t.Key)).Select((row, i) => { if (t.FixedRows is { } fr && i < fr.Count) row["__row"] = fr[i]; return row; }).ToList());
            foreach (var s in def.Sections.Where(s => s.Repeatable))
                Grid(wb, names, s.Title, def.Fields.Where(f => f.Section == s.Key && f.Type != "instruction").ToList(), Rows(values.GetValueOrDefault(s.Key)));
            return File(wb, $"{e.RecordNo} - {v.Title}.xlsx");
        }).RequireAny(Permissions.FormsView);

        // Every record of one form: one row each, one column per top-level field.
        g.MapGet("/{id:guid}/xlsx", async (Guid id, TorqdDb db) =>
        {
            var d = await db.FormDesigns.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            var entries = await db.FormEntries.AsNoTracking().Where(x => x.DesignId == id).OrderBy(x => x.Year).ThenBy(x => x.Seq).ToListAsync();
            var versions = await db.FormDesignVersions.AsNoTracking().Where(x => x.DesignId == id).ToDictionaryAsync(x => x.Id);
            var latest = versions.Values.OrderByDescending(x => x.Number).FirstOrDefault();
            var def = FormDefinitions.Parse(latest?.DefinitionJson ?? d.DraftJson);
            var repeatable = def.Sections.Where(s => s.Repeatable).Select(s => s.Key).ToHashSet();
            var fields = def.Fields.Where(f => f.Type != "instruction" && (f.Section is null || !repeatable.Contains(f.Section))).ToList();
            using var wb = new XLWorkbook();
            var ws = wb.AddWorksheet("Records");
            string[] fixedCols = ["Record No.", "Rev", "Reference", "Status", "Started", "Started by", "Signed off"];
            for (var i = 0; i < fixedCols.Length; i++) ws.Cell(1, i + 1).Value = fixedCols[i];
            for (var i = 0; i < fields.Count; i++) ws.Cell(1, fixedCols.Length + i + 1).Value = fields[i].Label;
            ws.Row(1).Style.Font.Bold = true;
            var r = 2;
            foreach (var e in entries)
            {
                var vals = BuiltFormEndpoints.Values(e);
                ws.Cell(r, 1).Value = e.RecordNo; ws.Cell(r, 2).Value = versions.GetValueOrDefault(e.VersionId)?.Rev ?? ""; SetCell(ws.Cell(r, 3), e.Reference);
                ws.Cell(r, 4).Value = e.Status; ws.Cell(r, 5).Value = e.CreatedAt; SetCell(ws.Cell(r, 6), e.CreatedByName); SetCell(ws.Cell(r, 7), e.SignedOffAt);
                for (var i = 0; i < fields.Count; i++) SetCell(ws.Cell(r, fixedCols.Length + i + 1), Typed(fields[i], vals.GetValueOrDefault(fields[i].Key)));
                r++;
            }
            ws.SheetView.FreezeRows(1);
            ws.Columns().AdjustToContents(1, Math.Min(r, 200), 8, 60);
            DateFormats.Apply(ws);
            return File(wb, $"{d.DocumentId ?? "Form"} - {d.Title} - records.xlsx");
        }).RequireAny(Permissions.FormsView);
    }

    static IResult File(XLWorkbook wb, string name)
    {
        var ms = new MemoryStream(); wb.SaveAs(ms); ms.Position = 0;
        var safe = string.Concat(name.Where(c => !Path.GetInvalidFileNameChars().Contains(c)));
        return Results.File(ms, Xlsx, safe);
    }

    static string Short(string title) { var s = string.Concat(title.Where(c => !"[]*?/\\:".Contains(c))).Trim(); return s.Length > 31 ? s[..31].Trim() : s.Length == 0 ? "Table" : s; }

    static void Grid(XLWorkbook wb, HashSet<string> names, string title, List<FormField> cols, List<Dictionary<string, string?>> rows)
    {
        var name = Short(title); var k = 2;
        while (!names.Add(name)) { var suffix = $" {k++}"; name = (Short(title).Length + suffix.Length > 31 ? Short(title)[..(31 - suffix.Length)] : Short(title)) + suffix; }
        var ws = wb.AddWorksheet(name);
        for (var i = 0; i < cols.Count; i++) ws.Cell(1, i + 1).Value = cols[i].Label;
        ws.Row(1).Style.Font.Bold = true;
        for (var r = 0; r < rows.Count; r++)
            for (var i = 0; i < cols.Count; i++) SetCell(ws.Cell(r + 2, i + 1), Typed(cols[i], rows[r].GetValueOrDefault(cols[i].Key)));
        ws.Columns().AdjustToContents(1, Math.Min(rows.Count + 1, 200), 8, 60);
        DateFormats.Apply(ws);
    }

    static List<Dictionary<string, string?>> Rows(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            using var doc = JsonDocument.Parse(json);
            var arr = doc.RootElement;
            // Tables are saved as {"rows":[...]} (with totals beside them); older or hand-made values may be a bare array.
            if (arr.ValueKind == JsonValueKind.Object && arr.TryGetProperty("rows", out var inner)) arr = inner;
            if (arr.ValueKind != JsonValueKind.Array) return [];
            return arr.EnumerateArray().Where(r => r.ValueKind == JsonValueKind.Object).Select(r => r.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind switch
            {
                JsonValueKind.Null or JsonValueKind.Undefined => null,
                JsonValueKind.String => p.Value.GetString(),
                _ => p.Value.GetRawText(),
            })).ToList();
        }
        catch (JsonException) { return []; }
    }

    /// <summary>Numbers as numbers and dates as dates (shown MM/DD/YYYY); everything else as the text that was entered.</summary>
    static object? Typed(FormField f, string? v)
    {
        if (string.IsNullOrEmpty(v)) return null;
        if (FormDefinitions.NumericTypes.Contains(f.Type) && decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var n)) return n;
        if (f.Type == "date" && DateTime.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d;
        if (f.Type == "datetime" && DateTimeOffset.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dt)) return dt.UtcDateTime;
        if (f.Type == "boolean") return v == "true" ? "Yes" : v == "false" ? "No" : v;
        if (f.Type == "passfail") return v switch { "pass" => "PASS", "fail" => "FAIL", "na" => "N/A", _ => v };
        if (f.Type == "multichoice") { try { return string.Join(", ", JsonSerializer.Deserialize<List<string>>(v) ?? []); } catch (JsonException) { return v; } }
        if (f.Type is "attachment" or "photo") { try { var c = (JsonSerializer.Deserialize<List<Guid>>(v) ?? []).Count; return $"{c} file{(c == 1 ? "" : "s")}"; } catch (JsonException) { return v; } }
        return v;
    }

    static void SetCell(IXLCell c, object? v)
    {
        switch (v)
        {
            case null: break;
            case decimal d: c.Value = d; break;
            case DateTime dt: c.Value = dt; break;
            default: c.Value = v.ToString(); break;
        }
    }
}
