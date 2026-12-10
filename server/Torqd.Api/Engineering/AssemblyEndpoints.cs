using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;

namespace Torqd.Api.Engineering;

/// <summary>The assembly columns, in the order of Shawn's CSA workbook, with the header each one is read from.</summary>
public static class PartAssemblyFields
{
    public static readonly (string Name, string Header)[] All =
    [
        (nameof(PartAssembly.OreillyPn), "OREILLY PN"), (nameof(PartAssembly.NapaPn), "NAPA PN"), (nameof(PartAssembly.NapaCaPn), "NAPA CA PN"),
        (nameof(PartAssembly.NissanPn), "NISSAN PN"), (nameof(PartAssembly.NapaUsPn), "NAPA US PN"), (nameof(PartAssembly.SensenNumber), "DRAWING NUMBER (SENSEN #)"),
        (nameof(PartAssembly.JinboPn), "JINBO PART #"),
        (nameof(PartAssembly.TopNutPn), "TOP NUT PN"), (nameof(PartAssembly.SpringPn), "SPRING PN"), (nameof(PartAssembly.SpringSeatPn), "SPRING SEAT PN"),
        (nameof(PartAssembly.SpringRestPn), "SPRING REST PN"), (nameof(PartAssembly.TopMountPn), "TOP MOUNT PN"),
    ];
    /// <summary>Other headers the same column is written under. The first header in <see cref="All"/> is the one a missing-column note uses.</summary>
    public static readonly Dictionary<string, string[]> Aliases = new()
    {
        [nameof(PartAssembly.JinboPn)] = ["JINBO PART", "JINBO PN", "JINBO #", "JINBO PART NUMBER"],
    };
    public static readonly string[] Names = All.Select(f => f.Name).ToArray();
    public static int MaxLength(string name) => name == nameof(PartAssembly.JinboPn) ? 500 : 100;
    static readonly Dictionary<string, System.Reflection.PropertyInfo> Props = typeof(PartAssembly).GetProperties().ToDictionary(p => p.Name);
    public static string? Get(PartAssembly a, string name) => (string?)Props[name].GetValue(a);
    public static void Set(PartAssembly a, string name, string? v) => Props[name].SetValue(a, string.IsNullOrWhiteSpace(v) ? null : v.Trim());
    public static bool Empty(PartAssembly a) => Names.All(n => Get(a, n) is null);
    public static Dictionary<string, string?> ToDict(PartAssembly a) => Names.ToDictionary(n => char.ToLowerInvariant(n[0]) + n[1..], n => Get(a, n));
}

public static class AssemblyEndpoints
{
    public record AssemblySave(Dictionary<string, string?> Values);

    /// <summary>The assembly block for the part detail. For CSA only, the SENSEN # is the drawing number, so it is shown with that drawing when one exists (no link is made).</summary>
    public static async Task<object?> ForPart(TorqdDb db, Guid partId, string lineName)
    {
        var a = await db.PartAssemblies.AsNoTracking().FirstOrDefaultAsync(x => x.PartId == partId);
        if (a is null) return null;
        object? drawing = null;
        if (string.Equals(lineName.Trim(), "CSA", StringComparison.OrdinalIgnoreCase) && a.SensenNumber is { } sen)
        {
            var key = DrawingKeys.Key(sen);
            drawing = await db.Drawings.AsNoTracking().Where(d => d.NumberKey == key).Select(d => new { d.Id, d.DrawingNumber }).FirstOrDefaultAsync();
        }
        return new { values = PartAssemblyFields.ToDict(a), a.UpdatedAt, a.UpdatedByName, sensenDrawing = drawing };
    }

    public static void MapAssemblies(this RouteGroupBuilder g)
    {
        g.MapPut("/parts/{id:guid}/assembly", async (Guid id, AssemblySave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var p = await db.Parts.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            var a = await db.PartAssemblies.FirstOrDefaultAsync(x => x.PartId == id);
            var isNew = a is null;
            a ??= new PartAssembly { PartId = id };
            var given = (req.Values ?? new()).ToDictionary(k => k.Key, k => k.Value, StringComparer.OrdinalIgnoreCase);
            foreach (var n in PartAssemblyFields.Names)
            {
                if (!given.TryGetValue(n, out var v)) continue;
                if (v is not null && v.Trim().Length > PartAssemblyFields.MaxLength(n)) return Validate.Problem("A part number is too long.");
                PartAssemblyFields.Set(a, n, v);
            }
            a.UpdatedAt = DateTime.UtcNow; a.UpdatedByName = (await current.GetAsync())?.DisplayName;
            if (PartAssemblyFields.Empty(a)) { if (!isNew) db.PartAssemblies.Remove(a); }
            else if (isNew) db.PartAssemblies.Add(a);
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "part", id.ToString(), $"Edited assembly components of {p.PartNumber}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.PartsEdit);

        // Fill assembly components from the CSA assemblies workbook. Matches parts already in the picked line by
        // OREILLY PN or SENSEN #; never adds parts. Preview first; saved only when confirmed.
        g.MapPost("/assemblies/import", async (HttpRequest request, TorqdDb db, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) return Validate.Problem("Send the workbook as a form upload.");
            var form = await request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file");
            if (file is null) return Validate.Problem("Choose the CSA assemblies workbook.");
            var line = Guid.TryParse(form["lineId"], out var lineId) ? await db.ProductLines.AsNoTracking().FirstOrDefaultAsync(l => l.Id == lineId, ct) : null;
            if (line is null) return Validate.Problem("Pick the product line whose parts get the components.");
            var confirm = form["confirm"] == "true";
            PartsImport.Table table;
            try { await using var s = file.OpenReadStream(); var ms = new MemoryStream(); await s.CopyToAsync(ms, ct); ms.Position = 0; table = PartsImport.Read(ms, file.FileName); }
            catch (InvalidDataException e) { return Validate.Problem(e.Message); }
            catch { return Validate.Problem("That file couldn't be read. Save it as .xlsx or .csv and try again."); }
            int headerRow = -1, upcCol = -1; var cols = new Dictionary<string, int>();
            for (var i = 0; i < Math.Min(10, table.Rows.Count) && headerRow < 0; i++)
            {
                var hdr = table.Rows[i].Select(h => h.Trim().ToUpperInvariant()).ToList();
                if (!hdr.Contains("OREILLY PN")) continue;
                headerRow = i;
                foreach (var (n, h) in PartAssemblyFields.All)
                {
                    var c = hdr.IndexOf(h);
                    if (c < 0 && PartAssemblyFields.Aliases.TryGetValue(n, out var aliases))
                    {
                        foreach (var a in aliases) { var at = hdr.IndexOf(a); if (at >= 0) { c = at; break; } }
                    }
                    if (c >= 0) cols[n] = c;
                }
                upcCol = hdr.IndexOf("UPC CODE");
            }
            if (headerRow < 0) return Validate.Problem("No OREILLY PN column was found in the first 10 rows.");

            var parts = await db.Parts.AsNoTracking().Where(p => p.ProductLineId == lineId).Select(p => new { p.Id, p.PartKey, p.PartNumber, p.Upc }).ToListAsync(ct);
            var byKey = parts.ToDictionary(p => p.PartKey);
            var have = await db.PartAssemblies.Where(a => parts.Select(p => p.Id).Contains(a.PartId)).ToDictionaryAsync(a => a.PartId, ct);
            var me = (await current.GetAsync())?.DisplayName;
            var rows = new List<object>(); var used = new HashSet<Guid>(); int changed = 0, same = 0, noPart = 0, upcFilled = 0, upcDiffers = 0;
            var upcTo = new Dictionary<Guid, string>(); // the part's own UPC field, filled only where it is blank
            for (var i = headerRow + 1; i < table.Rows.Count; i++)
            {
                var r = table.Rows[i];
                if (r.All(string.IsNullOrWhiteSpace)) continue;
                var vals = PartAssemblyFields.Names.ToDictionary(n => n, n => cols.TryGetValue(n, out var c) && c < r.Count && !string.IsNullOrWhiteSpace(r[c]) ? r[c].Trim() : null);
                var upc = upcCol >= 0 && upcCol < r.Count && !string.IsNullOrWhiteSpace(r[upcCol]) ? r[upcCol].Trim() : null;
                var or = vals[nameof(PartAssembly.OreillyPn)]; var sen = vals[nameof(PartAssembly.SensenNumber)];
                var hits = new[] { or, sen }.Where(x => x is not null).Select(x => byKey.GetValueOrDefault(x!.ToLowerInvariant())).Where(x => x is not null).Distinct().ToList();
                if (hits.Count == 0) { noPart++; continue; }
                foreach (var p in hits)
                {
                    string outcome, message = "";
                    if (vals.Any(kv => kv.Value is { } s && s.Length > PartAssemblyFields.MaxLength(kv.Key)) || upc is { Length: > 14 }) { outcome = "invalid"; message = "A value is too long (part numbers up to 100 characters, a Jinbo part # up to 500, UPC up to 14)."; }
                    else if (!used.Add(p!.Id)) { outcome = "skip"; message = "Another row already matched this part. The first row is used."; }
                    else
                    {
                        var isNew = !have.TryGetValue(p.Id, out var a);
                        a ??= new PartAssembly { PartId = p.Id };
                        var before = PartAssemblyFields.Names.Select(n => PartAssemblyFields.Get(a, n)).ToList();
                        // the workbook row replaces the part's components as a whole: what it leaves blank is blank
                        foreach (var n in PartAssemblyFields.Names) PartAssemblyFields.Set(a, n, vals[n]);
                        var upcNew = false;
                        if (upc is not null && p.Upc is null) { upcTo[p.Id] = upc; upcNew = true; upcFilled++; }
                        else if (upc is not null && !string.Equals(p.Upc!.Trim(), upc, StringComparison.Ordinal)) { upcDiffers++; message = $"UPC in the file ({upc}) differs from the part's UPC ({p.Upc}); the part's UPC is left as it is."; }
                        if (!isNew && !upcNew && before.SequenceEqual(PartAssemblyFields.Names.Select(n => PartAssemblyFields.Get(a, n)))) { outcome = "same"; same++; }
                        else
                        {
                            outcome = isNew ? "add" : "update"; changed++;
                            a.UpdatedAt = DateTime.UtcNow; a.UpdatedByName = me;
                            if (isNew && !PartAssemblyFields.Empty(a)) { db.PartAssemblies.Add(a); have[p.Id] = a; }
                            else if (!isNew && PartAssemblyFields.Empty(a)) db.PartAssemblies.Remove(a);
                        }
                    }
                    rows.Add(new { row = i + 1, partId = p!.Id, p.PartNumber, upc, outcome, message, values = vals.ToDictionary(k => char.ToLowerInvariant(k.Key[0]) + k.Key[1..], k => k.Value) });
                }
            }
            if (confirm && changed > 0)
            {
                foreach (var part in await db.Parts.Where(x => upcTo.Keys.Contains(x.Id)).ToListAsync(ct))
                    if (part.Upc is null) { part.Upc = upcTo[part.Id]; part.UpdatedAt = DateTime.UtcNow; part.UpdatedByName = me; }
                await db.SaveChangesAsync(ct);
                await audit.RecordAsync("edit", "product-line", lineId.ToString(), $"Filled assembly components for {changed} parts in {line.Name} from {file.FileName}");
            }
            return Results.Ok(new
            {
                saved = confirm && changed > 0, changed, same, rowsWithoutPart = noPart, upcFilled, upcDiffers,
                missing = PartAssemblyFields.All.Where(f => !cols.ContainsKey(f.Name)).Select(f => f.Header), rows,
            });
        }).RequireAny(Permissions.PartsEdit).ImportsOn();
    }
}
