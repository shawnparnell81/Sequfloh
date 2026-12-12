using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Files;
using Torqd.Api.Services;

namespace Torqd.Api.Planning;

public record SheetSave(bool Save, DateTime? UpdatedAt, List<PlanningSheetEngine.GridSize>? Grids, List<PlanningSheetEngine.Input>? Inputs);
public record SheetCopy(Guid? FolderId, string? FileName, bool AsNewVersion);

/// <summary>
/// The planning workbooks opened and filled in the app, the same way a Validation or Development form is:
/// type into the sheet, save, print, and keep a copy under a file name the person types.
/// </summary>
public static class PlanningSheetEndpoints
{
    const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static void MapPlanningSheets(this WebApplication app)
    {
        Map(app, "apqp", "/api/apqp");
        Map(app, "ppap", "/api/ppap");
        Map(app, "pfmea", "/api/pfmea");
        Map(app, "control-plan", "/api/control-plans");
    }

    static void Map(WebApplication app, string kind, string prefix)
    {
        var g = app.MapGroup(prefix);
        g.MapGet("/{id:guid}/sheet", async (Guid id, TorqdDb db, CurrentUser current) =>
        {
            var found = await Load(db, kind, id);
            if (found is null) return Results.NotFound();
            var bytes = found.Bytes ?? await Build(db, kind, id);
            if (bytes is null) return Results.NotFound();
            var book = PlanningSheetEngine.Read(bytes);
            var line = await ProductLine(db, found.PartId);
            return Results.Ok(new
            {
                sheets = book.Sheets, updatedAt = found.UpdatedAt, editable = await CanEdit(current, kind, found.Status),
                downloadName = found.DownloadName, productLine = line, partNumber = found.PartNumber,
            });
        }).RequireAny(Permissions.PlanningView);

        g.MapPut("/{id:guid}/sheet", async (Guid id, SheetSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var row = await Track(db, kind, id);
            if (row is null) return Results.NotFound();
            if (!await CanEdit(current, kind, row.Status)) return Validate.Problem("This form can't be edited now.", 409);
            if (StaleSave.IfStale(req.UpdatedAt, row.Updated()) is { } stale) return stale;
            var template = await Build(db, kind, id);
            if (template is null) return Results.NotFound();
            var filled = PlanningSheetEngine.Fill(template, req.Grids, req.Inputs);
            var book = PlanningSheetEngine.Read(filled);
            if (req.Save)
            {
                if (await Apply(db, kind, row.Entity, filled, book) is { } err) return Validate.Problem(err);
                row.Touch((await current.GetAsync())!.DisplayName);
                await db.SaveChangesAsync();
                await audit.RecordAsync("edit", kind, id.ToString(), $"Saved the {kind} form");
            }
            return Results.Ok(new { sheets = book.Sheets, updatedAt = row.Updated(), saved = req.Save });
        }).RequireAny(Permissions.PlanningEdit);

        g.MapPost("/{id:guid}/save-copy", async (Guid id, SheetCopy req, TorqdDb db, FileService files, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            if (!await current.HasAsync(Permissions.FilesUpload)) return Validate.Problem("Saving into Files needs permission to upload files.", 403);
            var found = await Load(db, kind, id);
            if (found is null) return Results.NotFound();
            if (req.FolderId is { } folder && !await db.Folders.AnyAsync(f => f.Id == folder, ct)) return Validate.Problem("That folder doesn't exist.", 404);
            var bytes = found.Bytes ?? await Build(db, kind, id);
            if (bytes is null) return Results.NotFound();
            var (name, nameErr) = FileNames.WithTypedName(found.DownloadName, req.FileName);
            if (nameErr is not null) return Validate.Problem(nameErr);
            var me = await FileEndpoints.ActorAsync(current);
            var r = await files.AddAsync(req.FolderId, name!, new MemoryStream(bytes), req.AsNewVersion ? AddMode.Version : AddMode.New, me, "Saved from a planning form", ct);
            if (r.Outcome == "conflict") return Results.Json(new { error = $"{name} is already in that folder.", conflict = true }, statusCode: 409);
            if (r.File is null || r.Outcome is not ("created" or "versioned")) return Validate.Problem(r.Message ?? "Couldn't save it there.", 409);
            await audit.RecordAsync("create", "file", r.File.Id.ToString(), $"Saved planning form {name} to Files");
            return Results.Ok(new { fileId = r.File.Id, outcome = r.Outcome, version = r.File.CurrentVersion, fileName = r.File.Name });
        }).RequireAny(Permissions.PlanningView);
    }

    public static async Task<bool> CanEdit(CurrentUser current, string kind, string status)
    {
        if (!await current.HasAsync(Permissions.PlanningEdit)) return false;
        return kind switch
        {
            "pfmea" or "control-plan" => status == "Draft",
            "ppap" => status is "Draft" or "Interim approval",
            "apqp" => status is not ("Completed" or "Cancelled"),
            _ => false,
        };
    }

    /// <summary>Keeps a saved workbook in step with the record when the record itself is edited. Does nothing until the form has been saved once.</summary>
    public static void Patch(byte[]? workbook, IReadOnlyList<(string Label, string? Value)> fields, Action<byte[]> set)
    {
        if (workbook is not { Length: > 0 }) return;
        set(PlanningSheetEngine.PatchLabels(workbook, fields));
    }

    public static void SyncApqp(ApqpProject p) => Patch(p.Workbook, [
        ("Project no.", p.Number), ("Title", p.Title), ("Part number", p.PartNumber), ("Customer", p.CustomerName),
        ("Target launch", p.TargetLaunch?.ToString("MM/dd/yyyy")), ("Project lead", p.LeadName), ("Scope", p.Scope), ("Current phase", p.Phase),
    ], b => p.Workbook = b);

    public static void SyncPpap(PpapSubmission p)
    {
        Patch(p.Workbook, [
            ("PPAP no.", p.Number), ("Part number", p.PartNumber), ("Revision", p.PartRevision), ("Customer", p.CustomerName),
            ("Submission level", p.Level.ToString()), ("Reason for submission", p.Reason),
        ], b => p.Workbook = b);
        if (p.Workbook is { Length: > 0 }) p.Workbook = PlanningSheetEngine.PatchIndex(p.Workbook, PlanningRules.Done(p.ElementsDone));
    }

    public static void SyncPfmea(Pfmea f) => Patch(f.Workbook, [("PPAP no.", f.Number), ("Part number", f.PartNumber), ("Revision", f.Revision)], b => f.Workbook = b);

    public static void SyncCp(ControlPlan c) => Patch(c.Workbook, [
        ("Phase", c.Phase), ("Control plan no.", c.Number), ("Key contact / phone", c.KeyContact), ("Part no. / rev", c.PartNumber),
    ], b => c.Workbook = b);

    sealed record Loaded(byte[]? Bytes, DateTime UpdatedAt, string Status, Guid? PartId, string? PartNumber, string DownloadName);
    sealed class Tracked(object Entity, string Status, Func<DateTime> Updated, Action<string> Touch)
    {
        public object Entity { get; } = Entity;
        public string Status { get; } = Status;
        public Func<DateTime> Updated { get; } = Updated;
        public Action<string> Touch { get; } = Touch;
    }

    static async Task<Loaded?> Load(TorqdDb db, string kind, Guid id)
    {
        switch (kind)
        {
            case "apqp":
                var a = await db.Set<ApqpProject>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
                return a is null ? null : new Loaded(a.Workbook, a.UpdatedAt, a.Phase, a.PartId, a.PartNumber, $"{a.Number} APQP.xlsx");
            case "ppap":
                var p = await db.Set<PpapSubmission>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
                return p is null ? null : new Loaded(p.Workbook, p.UpdatedAt, p.Status, p.PartId, p.PartNumber, $"{p.Number} {p.PartNumber} PPAP workbook.xlsx");
            case "pfmea":
                var f = await db.Set<Pfmea>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
                return f is null ? null : new Loaded(f.Workbook, f.UpdatedAt, f.Status, f.PartId, f.PartNumber, $"{f.Number} rev {f.Revision} PFMEA.xlsx");
            case "control-plan":
                var c = await db.Set<ControlPlan>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
                return c is null ? null : new Loaded(c.Workbook, c.UpdatedAt, c.Status, c.PartId, c.PartNumber, $"{c.Number} rev {c.Revision} Control Plan.xlsx");
            default: return null;
        }
    }

    static async Task<Tracked?> Track(TorqdDb db, string kind, Guid id)
    {
        switch (kind)
        {
            case "apqp":
                var a = await db.Set<ApqpProject>().FirstOrDefaultAsync(x => x.Id == id);
                return a is null ? null : new Tracked(a, a.Phase, () => a.UpdatedAt, name => { a.UpdatedAt = DateTime.UtcNow; a.UpdatedByName = name; });
            case "ppap":
                var p = await db.Set<PpapSubmission>().FirstOrDefaultAsync(x => x.Id == id);
                return p is null ? null : new Tracked(p, p.Status, () => p.UpdatedAt, name => { p.UpdatedAt = DateTime.UtcNow; p.UpdatedByName = name; });
            case "pfmea":
                var f = await db.Set<Pfmea>().FirstOrDefaultAsync(x => x.Id == id);
                return f is null ? null : new Tracked(f, f.Status, () => f.UpdatedAt, name => { f.UpdatedAt = DateTime.UtcNow; f.UpdatedByName = name; });
            case "control-plan":
                var c = await db.Set<ControlPlan>().FirstOrDefaultAsync(x => x.Id == id);
                return c is null ? null : new Tracked(c, c.Status, () => c.UpdatedAt, name => { c.UpdatedAt = DateTime.UtcNow; c.UpdatedByName = name; });
            default: return null;
        }
    }

    static Task<byte[]?> Build(TorqdDb db, string kind, Guid id) => kind switch
    {
        "apqp" => BuildOne(db.Set<ApqpProject>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id), p => PlanningWorkbooks.ApqpBytes(db, p!)),
        "ppap" => BuildOne(db.Set<PpapSubmission>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id), p => PlanningWorkbooks.PpapBytes(db, p!)),
        "pfmea" => BuildOne(db.Set<Pfmea>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id), p => PlanningWorkbooks.PfmeaBytes(db, p!)),
        "control-plan" => BuildOne(db.Set<ControlPlan>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id), p => PlanningWorkbooks.ControlPlanBytes(db, p!)),
        _ => Task.FromResult<byte[]?>(null),
    };

    static async Task<byte[]?> BuildOne<T>(Task<T?> load, Func<T, Task<byte[]>> build) where T : class
    {
        var row = await load;
        return row is null ? null : await build(row);
    }

    static async Task<string?> ProductLine(TorqdDb db, Guid? partId)
    {
        if (partId is not { } id) return null;
        var lineId = await db.Parts.Where(p => p.Id == id).Select(p => (Guid?)p.ProductLineId).FirstOrDefaultAsync();
        return lineId is { } lid ? await db.ProductLines.Where(l => l.Id == lid).Select(l => l.Name).FirstOrDefaultAsync() : null;
    }

    static async Task<string?> Apply(TorqdDb db, string kind, object entity, byte[] filled, PlanningSheetEngine.Book book)
    {
        switch (kind)
        {
            case "apqp": return await ApplyApqp(db, (ApqpProject)entity, filled, book);
            case "ppap": return await ApplyPpap(db, (PpapSubmission)entity, filled, book);
            case "pfmea": return await ApplyPfmea(db, (Pfmea)entity, filled, book);
            case "control-plan": return await ApplyCp(db, (ControlPlan)entity, filled, book);
            default: return "Unknown form.";
        }
    }

    static string At(PlanningSheetEngine.Sheet? sheet, string label) =>
        sheet is null ? "" : InputAfterLabel(sheet, label) ?? "";

    static string? InputAfterLabel(PlanningSheetEngine.Sheet sheet, string label)
    {
        foreach (var row in sheet.Rows)
        {
            var cells = row.Cells;
            for (var i = 0; i < cells.Count; i++)
            {
                if (cells[i].Kind != "label" || !cells[i].Text.Trim().Equals(label, StringComparison.Ordinal)) continue;
                for (var k = i + 1; k < cells.Count; k++)
                    if (cells[k].Kind == "input") return cells[k].Text;
            }
        }
        return null;
    }

    static async Task<string?> KeepNumber(string? typed, string current, string currentKey, Func<string, Task<bool>> taken, Action<string, string> set)
    {
        var n = (typed ?? "").Trim();
        if (n.Length == 0 || n == current) return null;
        if (n.Length > 20) return "The number can be up to 20 characters.";
        var key = n.ToUpperInvariant();
        if (key != currentKey && await taken(key)) return "That number is already used.";
        set(n, key);
        return null;
    }

    static async Task<string?> ApplyApqp(TorqdDb db, ApqpProject p, byte[] filled, PlanningSheetEngine.Book book)
    {
        var s = book.Sheets.FirstOrDefault(x => x.Name == "APQP Timing & Gates");
        var err = await KeepNumber(At(s, "Project no."), p.Number, p.NumberKey, key => db.Set<ApqpProject>().AnyAsync(x => x.NumberKey == key && x.Id != p.Id), (n, k) => { p.Number = n; p.NumberKey = k; });
        if (err is not null) return err;
        var title = At(s, "Title").Trim();
        if (title.Length > 0) p.Title = title.Length > 300 ? title[..300] : title;
        var part = At(s, "Part number").Trim();
        if (part.Length > 0) p.PartNumber = part.Length > 200 ? part[..200] : part;
        p.CustomerName = Blank(At(s, "Customer"), 200);
        p.LeadName = Blank(At(s, "Project lead"), 200);
        p.Scope = Blank(At(s, "Scope"), 8000);
        var launch = At(s, "Target launch").Trim();
        p.TargetLaunch = launch.Length == 0 ? null : PlanningSheetEngine.TryDate(launch, out var dt) ? DateOnly.FromDateTime(dt) : p.TargetLaunch;
        p.Workbook = filled;
        return null;
    }

    static async Task<string?> ApplyPpap(TorqdDb db, PpapSubmission p, byte[] filled, PlanningSheetEngine.Book book)
    {
        var s = book.Sheets.FirstOrDefault(x => x.Name.StartsWith("00", StringComparison.Ordinal));
        var err = await KeepNumber(At(s, "PPAP no."), p.Number, p.NumberKey, key => db.Set<PpapSubmission>().AnyAsync(x => x.NumberKey == key && x.Id != p.Id), (n, k) => { p.Number = n; p.NumberKey = k; });
        if (err is not null) return err;
        var part = At(s, "Part number").Trim();
        if (part.Length > 0) p.PartNumber = part.Length > 200 ? part[..200] : part;
        var rev = At(s, "Revision").Trim();
        if (rev.Length > 0) p.PartRevision = rev.Length > 40 ? rev[..40] : rev;
        p.CustomerName = Blank(At(s, "Customer"), 200);
        if (int.TryParse(At(s, "Submission level").Trim(), out var level) && level is >= 1 and <= 5) p.Level = level;
        var reason = At(s, "Reason for submission").Trim();
        if (PlanningRules.Reasons.Contains(reason)) p.Reason = reason;
        if (s?.GridFirst is int first && s.GridLast is int last)
        {
            var done = new List<string>();
            var i = 0;
            for (var r = first; r <= last && i < PlanningRules.Elements.Length; r++, i++)
            {
                var status = s.Rows.FirstOrDefault(x => x.Number == r)?.Cells.FirstOrDefault(c => c.Col == 4)?.Text ?? "";
                if (status.Trim().Equals("Complete", StringComparison.OrdinalIgnoreCase)) done.Add(PlanningRules.Elements[i].Key);
            }
            p.ElementsDone = string.Join(',', done);
        }
        p.Workbook = filled;
        return null;
    }

    static async Task<string?> ApplyPfmea(TorqdDb db, Pfmea f, byte[] filled, PlanningSheetEngine.Book book)
    {
        var s = book.Sheets.FirstOrDefault(x => x.Name == "PFMEA");
        var err = await KeepNumber(At(s, "PPAP no."), f.Number, f.NumberKey, key => db.Set<Pfmea>().AnyAsync(x => x.NumberKey == key && x.Id != f.Id), (n, k) => { f.Number = n; f.NumberKey = k; });
        if (err is not null) return err;
        var part = At(s, "Part number").Trim();
        if (part.Length > 0) f.PartNumber = part.Length > 200 ? part[..200] : part;
        var rev = At(s, "Revision").Trim();
        if (rev.Length > 0 && rev.Length <= 20) f.Revision = rev;
        if (s?.GridFirst is int first && s.GridLast is int last)
        {
            var old = await db.Set<PfmeaLine>().Where(l => l.PfmeaId == f.Id).ToListAsync();
            db.RemoveRange(old);
            var seq = 1;
            for (var r = first; r <= last; r++)
            {
                string G(int col) => s.Rows.FirstOrDefault(x => x.Number == r)?.Cells.FirstOrDefault(c => c.Col == col)?.Text?.Trim() ?? "";
                var step = G(1); var mode = G(3); var effect = G(4); var cause = G(7);
                if (step.Length == 0 && mode.Length == 0 && effect.Length == 0 && cause.Length == 0 && G(5).Length == 0) continue;
                if (!Score(G(5), out var sev) || !Score(G(9), out var occ) || !Score(G(11), out var det)) continue;
                if (step.Length == 0 || mode.Length == 0 || effect.Length == 0 || cause.Length == 0) continue;
                var typed = G(6);
                var cls = typed is "SC" or "CC" ? typed : sev >= 9 ? "CC" : "none";
                var ap = G(13) is "H" or "M" or "L" ? G(13) : PlanningRules.ActionPriority(sev, occ, det);
                var rpn = int.TryParse(G(12), out var n) ? n : sev * occ * det;
                db.Add(new PfmeaLine
                {
                    PfmeaId = f.Id, Seq = seq++, ProcessStep = Cut(step, 300), Function = Blank(G(2), 2000), FailureMode = Cut(mode, 500), Effect = Cut(effect, 2000),
                    Severity = sev, Classification = cls, Cause = Cut(cause, 2000), PreventionControls = Blank(G(8), 2000), Occurrence = occ,
                    DetectionControls = Blank(G(10), 2000), Detection = det, Rpn = rpn, ActionPriority = ap, RecommendedAction = Blank(G(14), 4000),
                });
            }
        }
        f.Workbook = filled;
        return null;
    }

    static async Task<string?> ApplyCp(TorqdDb db, ControlPlan c, byte[] filled, PlanningSheetEngine.Book book)
    {
        var s = book.Sheets.FirstOrDefault(x => x.Name == "Control Plan");
        var err = await KeepNumber(At(s, "Control plan no."), c.Number, c.NumberKey, key => db.Set<ControlPlan>().AnyAsync(x => x.NumberKey == key && x.Id != c.Id), (n, k) => { c.Number = n; c.NumberKey = k; });
        if (err is not null) return err;
        var phase = At(s, "Phase").Trim();
        if (phase is "Prototype" or "Pre-launch" or "Production") c.Phase = phase;
        c.KeyContact = Blank(At(s, "Key contact / phone"), 200);
        var part = At(s, "Part no. / rev").Trim();
        if (part.Length > 0) c.PartNumber = part.Length > 200 ? part[..200] : part.Split(' ')[0];
        if (s?.GridFirst is int first && s.GridLast is int last)
        {
            var old = await db.Set<ControlPlanLine>().Where(l => l.ControlPlanId == c.Id).ToListAsync();
            string Key(string op, string step, string ch, string type) => $"{op.Trim()}|{step.Trim()}|{ch.Trim()}|{type}";
            var links = old.GroupBy(l => Key(l.OperationNo, l.ProcessStep, l.Characteristic, l.CharacteristicType)).ToDictionary(g => g.Key, g => g.First().PfmeaLineId);
            db.RemoveRange(old);
            var seq = 1;
            for (var r = first; r <= last; r++)
            {
                string G(int col) => s.Rows.FirstOrDefault(x => x.Number == r)?.Cells.FirstOrDefault(c => c.Col == col)?.Text?.Trim() ?? "";
                var op = G(1); var step = G(2); var product = G(5); var process = G(6);
                if (op.Length == 0 && step.Length == 0 && product.Length == 0 && process.Length == 0) continue;
                var spec = G(8); var method = G(9); var sample = G(10); var freq = G(11); var reaction = G(13);
                var special = G(7) is "SC" or "CC" ? G(7) : "none";
                void Add(string characteristic, string type)
                {
                    if (op.Length == 0 || step.Length == 0 || characteristic.Length == 0 || spec.Length == 0 || method.Length == 0 || sample.Length == 0 || freq.Length == 0 || reaction.Length == 0) return;
                    links.TryGetValue(Key(op, step, characteristic, type), out var link);
                    db.Add(new ControlPlanLine
                    {
                        ControlPlanId = c.Id, Seq = seq++, OperationNo = Cut(op, 40), ProcessStep = Cut(step, 300), MachineTooling = Blank(G(3), 300),
                        Characteristic = Cut(characteristic, 300), CharacteristicType = type, SpecialCharacteristic = special, Specification = Cut(spec, 300),
                        MeasurementMethod = Cut(method, 300), SampleSize = Cut(sample, 60), Frequency = Cut(freq, 100), ControlMethod = Blank(G(12), 300),
                        ReactionPlan = Cut(reaction, 4000), Responsible = Blank(G(14), 200), PfmeaLineId = link,
                    });
                }
                if (product.Length > 0) Add(product, "Product");
                if (process.Length > 0) Add(process, "Process");
            }
        }
        c.Workbook = filled;
        return null;
    }

    static bool Score(string text, out int n)
    {
        n = 0;
        if (!int.TryParse(text, out n) && double.TryParse(text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var d)) n = (int)d;
        return n is >= 1 and <= 10;
    }

    static string Cut(string s, int max) => s.Length <= max ? s : s[..max];
    static string? Blank(string s, int max) => string.IsNullOrWhiteSpace(s) ? null : Cut(s.Trim(), max);
}
