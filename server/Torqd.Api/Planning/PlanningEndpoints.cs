using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Quality;
using Torqd.Api.Services;
using static Torqd.Api.Planning.PlanningRules;
using static Torqd.Api.Quality.QmsRules;

namespace Torqd.Api.Planning;

public record ApqpSave(string? Number, string? Title, Guid? PartId, string? PartNumber, Guid? CustomerId, string? CustomerName, string? LeadName, DateOnly? TargetLaunch, string? Scope, string? GateNotes);
public record PpapSave(string? Number, Guid? PartId, string? PartNumber, string? PartRevision, Guid? ApqpProjectId, Guid? CustomerId, string? CustomerName, int? Level, string? Reason, List<string>? ElementsDone, string? CustomerComments);
public record PfmeaSave(string? Number, string? Title, Guid? PartId, string? PartNumber, string? Team, DateOnly? NextReview);
public record PfmeaLineSave(string ProcessStep, string? Function, string FailureMode, string Effect, int Severity, string? Classification, string Cause,
    string? PreventionControls, int Occurrence, string? DetectionControls, int Detection, string? RecommendedAction, string? Responsible, DateOnly? TargetDate, string? ActionTaken);
public record CpSave(string? Number, string? Title, Guid? PartId, string? PartNumber, Guid? PfmeaId, string? Phase, string? KeyContact, string? ProcessFlowReference);
public record CpLineSave(string OperationNo, string ProcessStep, string? MachineTooling, string Characteristic, string? CharacteristicType, string? SpecialCharacteristic,
    string Specification, decimal? Lsl, decimal? Usl, string MeasurementMethod, string SampleSize, string Frequency, string? ControlMethod, string ReactionPlan, string? Responsible, Guid? PfmeaLineId);

/// <summary>APQP projects, PPAP submissions, PFMEAs and control plans.</summary>
public static class PlanningEndpoints
{
    public static void MapPlanning(this WebApplication app)
    {
        MapApqp(app);
        MapPpap(app);
        app.MapGet("/api/planning/options", () => Results.Ok(new
        {
            phases = Phases, elements = Elements.Select(e => new { key = e.Key, label = e.Label }), reasons = Reasons,
            required = Enumerable.Range(1, 5).ToDictionary(l => l.ToString(), l => Required(l)), ppapMoves = PpapMoves, docMoves = DocMoves,
        })).RequireAny(Permissions.PlanningView);
    }

    // ---- shared ---------------------------------------------------------------

    static async Task<(Guid? Id, string? Number, string? Err)> PartAsync(TorqdDb db, Guid? id, string? typed)
    {
        if (id is not { } pid) return (null, Clean(typed), null);
        var p = await db.Parts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == pid);
        return p is null ? (null, null, "That part isn't in the Part Master.") : (pid, Clean(typed) ?? p.PartNumber, null);
    }

    static async Task<(Guid? Id, string? Name, string? Err)> CustomerAsync(TorqdDb db, Guid? id, string? typed)
    {
        if (id is not { } cid) return (null, Clean(typed), null);
        var c = await db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cid);
        return c is null ? (null, null, "That customer isn't on the customer list.") : (cid, c.Name, null);
    }

    static async Task<string> NumberAsync(TorqdDb db, string table, string prefix, IQueryable<string> keys)
    {
        await db.Database.ExecuteSqlRawAsync($"LOCK TABLE {table} IN SHARE ROW EXCLUSIVE MODE");
        return NextNumber(prefix, LocalYear(), await keys.ToListAsync());
    }

    static IQueryable<T> Search<T>(IQueryable<T> rows, string? q, System.Linq.Expressions.Expression<Func<T, bool>> where) where T : class
        => string.IsNullOrWhiteSpace(q) ? rows : rows.Where(where);

    static string Like(string? q) => $"%{SystemEndpoints.EscapeLike((q ?? "").Trim())}%";

    // ---- APQP -----------------------------------------------------------------

    static void MapApqp(WebApplication app)
    {
        var g = app.MapGroup("/api/apqp");
        g.MapGet("", async (string? status, string? q, TorqdDb db) =>
        {
            var rows = db.Set<ApqpProject>().AsNoTracking().AsQueryable();
            if (status == "open") rows = rows.Where(x => x.Phase != "Completed" && x.Phase != "Cancelled");
            else if (!string.IsNullOrWhiteSpace(status)) rows = rows.Where(x => x.Phase == status);
            var like = Like(q);
            rows = Search(rows, q, x => EF.Functions.ILike(x.Number, like, "\\") || EF.Functions.ILike(x.Title, like, "\\") || EF.Functions.ILike(x.PartNumber ?? "", like, "\\"));
            return Results.Ok((await rows.OrderByDescending(x => x.CreatedAt).Take(1000).ToListAsync()).Select(x => new { x.Id, x.Number, x.Title, x.PartNumber, x.CustomerName, x.LeadName, x.TargetLaunch, status = x.Phase }));
        }).RequireAny(Permissions.PlanningView);

        g.MapGet("/{id:guid}", async (Guid id, TorqdDb db) =>
        {
            var p = await db.Set<ApqpProject>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            var ppaps = await db.Set<PpapSubmission>().AsNoTracking().Where(x => x.ApqpProjectId == id || (p.PartId != null && x.PartId == p.PartId)).Select(x => new { x.Id, x.Number, x.Level, x.Status }).ToListAsync();
            var pfmeas = p.PartId is null ? [] : await db.Set<Pfmea>().AsNoTracking().Where(x => x.PartId == p.PartId).Select(x => new { x.Id, x.Number, x.Revision, x.Status }).ToListAsync();
            var plans = p.PartId is null ? [] : await db.Set<ControlPlan>().AsNoTracking().Where(x => x.PartId == p.PartId).Select(x => new { x.Id, x.Number, x.Phase, x.Revision, x.Status }).ToListAsync();
            var at = Array.IndexOf(Phases, p.Phase);
            var next = p.Phase is "Completed" or "Cancelled" ? Array.Empty<string>() : at >= 0 && at + 1 < Phases.Length ? [Phases[at + 1], "Cancelled"] : ["Cancelled"];
            return Results.Ok(new { project = p, ppaps, pfmeas, plans, next });
        }).RequireAny(Permissions.PlanningView);

        g.MapPost("", async (ApqpSave r, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var me = (await current.GetAsync())!;
            var p = new ApqpProject { CreatedByName = me.DisplayName, UpdatedByName = me.DisplayName };
            if (await ApplyApqp(db, p, r) is { } err) return Validate.Problem(err);
            await using var tx = await db.Database.BeginTransactionAsync();
            if (string.IsNullOrWhiteSpace(r.Number)) p.Number = await NumberAsync(db, "apqp_projects", "APQP", db.Set<ApqpProject>().Select(x => x.NumberKey));
            p.NumberKey = p.Number.ToUpperInvariant();
            if (await db.Set<ApqpProject>().AnyAsync(x => x.NumberKey == p.NumberKey)) return Validate.Problem("That APQP number is already used.", 409);
            db.Add(p); await db.SaveChangesAsync(); await tx.CommitAsync();
            await audit.RecordAsync("create", "apqp", p.Id.ToString(), $"Created {p.Number}");
            return Results.Created($"/api/apqp/{p.Id}", new { id = p.Id, number = p.Number });
        }).RequireAny(Permissions.PlanningEdit);

        g.MapPut("/{id:guid}", async (Guid id, ApqpSave r, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var p = await db.Set<ApqpProject>().FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (p.Phase is "Completed" or "Cancelled") return Validate.Problem($"A {p.Phase.ToLowerInvariant()} project can't be edited.", 409);
            if (await ApplyApqp(db, p, r) is { } err) return Validate.Problem(err);
            var key = p.Number.ToUpperInvariant();
            if (key != p.NumberKey && await db.Set<ApqpProject>().AnyAsync(x => x.NumberKey == key && x.Id != id)) return Validate.Problem("That APQP number is already used.", 409);
            p.NumberKey = key; p.UpdatedAt = DateTime.UtcNow; p.UpdatedByName = (await current.GetAsync())!.DisplayName;
            PlanningSheetEndpoints.SyncApqp(p);
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "apqp", id.ToString(), $"Edited {p.Number}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.PlanningEdit);

        g.MapPost("/{id:guid}/status", async (Guid id, StatusMove r, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var p = await db.Set<ApqpProject>().FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            var at = Array.IndexOf(Phases, p.Phase);
            var ok = r.Status == "Cancelled" ? p.Phase is not ("Completed" or "Cancelled") : at >= 0 && at + 1 < Phases.Length && Phases[at + 1] == r.Status;
            if (!ok) return Validate.Problem($"A project in {p.Phase} can't move to {r.Status}.", 409);
            if (r.Status == "Cancelled" && string.IsNullOrWhiteSpace(r.Reason)) return Validate.Problem("Type why the project is cancelled.");
            if (r.Status is "Completed" or "Cancelled" && !(await current.PermissionsAsync()).Contains(Permissions.PlanningApprove))
                return Validate.Problem("Completing or cancelling a project needs the Approve planning permission.", 403);
            if (r.Status == "Validation" && p.PartId is { } pid)
            {
                var pf = await db.Set<Pfmea>().AnyAsync(x => x.PartId == pid && x.Status == "Released");
                var cp = await db.Set<ControlPlan>().AnyAsync(x => x.PartId == pid && x.Status == "Released");
                if (!pf || !cp) return Validate.Problem("Process design is done when the part has a released PFMEA and a released control plan.", 409);
            }
            if (r.Status == "Launch and feedback" && p.PartId is { } pid2 && !await db.Set<PpapSubmission>().AnyAsync(x => x.PartId == pid2 && (x.Status == "Approved" || x.Status == "Interim approval")))
                return Validate.Problem("Validation is done when the part has an approved (or interim) PPAP.", 409);
            var from = p.Phase;
            p.Phase = r.Status; p.UpdatedAt = DateTime.UtcNow; p.UpdatedByName = (await current.GetAsync())!.DisplayName;
            if (!string.IsNullOrWhiteSpace(r.Reason)) p.GateNotes = $"{p.GateNotes}\n{DateTime.UtcNow:MM/dd/yyyy} {from} → {r.Status}: {r.Reason.Trim()}".Trim();
            PlanningSheetEndpoints.SyncApqp(p);
            await db.SaveChangesAsync();
            await audit.RecordAsync("status", "apqp", id.ToString(), $"{p.Number}: {from} → {p.Phase}");
            return Results.Ok(new { status = p.Phase });
        }).RequireAny(Permissions.PlanningEdit);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var p = await db.Set<ApqpProject>().FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            db.Remove(p); await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "apqp", id.ToString(), $"Deleted {p.Number}");
            return Results.NoContent();
        }).RequireAny(Permissions.PlanningDelete);
    }

    static async Task<string?> ApplyApqp(TorqdDb db, ApqpProject p, ApqpSave r)
    {
        if (!string.IsNullOrWhiteSpace(r.Number)) p.Number = r.Number.Trim();
        if (r.Title is not null) p.Title = r.Title.Trim();
        if (string.IsNullOrWhiteSpace(p.Title)) return "Type a title.";
        var part = await PartAsync(db, r.PartId, r.PartNumber); if (part.Err is { } e1) return e1;
        var cust = await CustomerAsync(db, r.CustomerId, r.CustomerName); if (cust.Err is { } e2) return e2;
        (p.PartId, p.PartNumber, p.CustomerId, p.CustomerName) = (part.Id, part.Number, cust.Id, cust.Name);
        p.LeadName = Clean(r.LeadName); p.TargetLaunch = r.TargetLaunch; p.Scope = Clean(r.Scope);
        if (r.GateNotes is not null) p.GateNotes = Clean(r.GateNotes);
        return p.Number.Length > 20 ? "The number can be up to 20 characters." : null;
    }

    // ---- PPAP -----------------------------------------------------------------

    static void MapPpap(WebApplication app)
    {
        var g = app.MapGroup("/api/ppap");
        g.MapGet("", async (string? status, string? q, TorqdDb db) =>
        {
            var rows = db.Set<PpapSubmission>().AsNoTracking().AsQueryable();
            if (status == "open") rows = rows.Where(x => x.Status != "Approved" && x.Status != "Rejected");
            else if (!string.IsNullOrWhiteSpace(status)) rows = rows.Where(x => x.Status == status);
            var like = Like(q);
            rows = Search(rows, q, x => EF.Functions.ILike(x.Number, like, "\\") || EF.Functions.ILike(x.PartNumber ?? "", like, "\\") || EF.Functions.ILike(x.CustomerName ?? "", like, "\\"));
            var list = await rows.OrderByDescending(x => x.CreatedAt).Take(1000).ToListAsync();
            return Results.Ok(list.Select(x => new { x.Id, x.Number, x.PartNumber, x.PartRevision, x.CustomerName, x.Level, x.Reason, x.Status, x.SubmittedOn, x.DecisionOn,
                done = Done(x.ElementsDone).Intersect(Required(x.Level)).Count(), needed = Required(x.Level).Count }));
        }).RequireAny(Permissions.PlanningView);

        g.MapGet("/{id:guid}", async (Guid id, TorqdDb db) =>
        {
            var p = await db.Set<PpapSubmission>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            var done = Done(p.ElementsDone);
            var req = Required(p.Level);
            return Results.Ok(new
            {
                ppap = p, next = PpapMoves.GetValueOrDefault(p.Status) ?? [],
                elements = Elements.Select(e => new { key = e.Key, label = e.Label, required = req.Contains(e.Key), done = done.Contains(e.Key) }),
            });
        }).RequireAny(Permissions.PlanningView);

        g.MapPost("", async (PpapSave r, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var me = (await current.GetAsync())!;
            var p = new PpapSubmission { CreatedByName = me.DisplayName, UpdatedByName = me.DisplayName };
            if (await ApplyPpap(db, p, r) is { } err) return Validate.Problem(err);
            await using var tx = await db.Database.BeginTransactionAsync();
            if (string.IsNullOrWhiteSpace(r.Number)) p.Number = await NumberAsync(db, "ppap_submissions", "PPAP", db.Set<PpapSubmission>().Select(x => x.NumberKey));
            p.NumberKey = p.Number.ToUpperInvariant();
            if (await db.Set<PpapSubmission>().AnyAsync(x => x.NumberKey == p.NumberKey)) return Validate.Problem("That PPAP number is already used.", 409);
            db.Add(p); await db.SaveChangesAsync(); await tx.CommitAsync();
            await audit.RecordAsync("create", "ppap", p.Id.ToString(), $"Created {p.Number} (level {p.Level})");
            return Results.Created($"/api/ppap/{p.Id}", new { id = p.Id, number = p.Number });
        }).RequireAny(Permissions.PlanningEdit);

        g.MapPut("/{id:guid}", async (Guid id, PpapSave r, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var p = await db.Set<PpapSubmission>().FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (p.Status is not ("Draft" or "Interim approval")) return Validate.Problem($"A PPAP that is {p.Status} can't be edited.", 409);
            if (await ApplyPpap(db, p, r) is { } err) return Validate.Problem(err);
            var key = p.Number.ToUpperInvariant();
            if (key != p.NumberKey && await db.Set<PpapSubmission>().AnyAsync(x => x.NumberKey == key && x.Id != id)) return Validate.Problem("That PPAP number is already used.", 409);
            p.NumberKey = key; p.UpdatedAt = DateTime.UtcNow; p.UpdatedByName = (await current.GetAsync())!.DisplayName;
            PlanningSheetEndpoints.SyncPpap(p);
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "ppap", id.ToString(), $"Edited {p.Number}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.PlanningEdit);

        g.MapPost("/{id:guid}/status", async (Guid id, StatusMove r, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var p = await db.Set<PpapSubmission>().FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (r.Status is "Approved" or "Interim approval" or "Rejected" && !(await current.PermissionsAsync()).Contains(Permissions.PlanningApprove))
                return Validate.Problem("Recording the customer's decision needs the Approve planning permission.", 403);
            if (r.Status is "Interim approval" or "Rejected" && string.IsNullOrWhiteSpace(r.Reason)) return Validate.Problem("Type the customer's reason.");
            if (PpapBlock(p, r.Status) is { } why) return Validate.Problem(why, 409);
            var from = p.Status;
            p.Status = r.Status;
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            if (r.Status == "Submitted") p.SubmittedOn = today;
            if (r.Status is "Approved" or "Interim approval" or "Rejected") p.DecisionOn = today;
            if (!string.IsNullOrWhiteSpace(r.Reason)) p.CustomerComments = $"{p.CustomerComments}\n{today:MM/dd/yyyy} {r.Status}: {r.Reason.Trim()}".Trim();
            p.UpdatedAt = DateTime.UtcNow; p.UpdatedByName = (await current.GetAsync())!.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("status", "ppap", id.ToString(), $"{p.Number}: {from} → {p.Status}");
            return Results.Ok(new { status = p.Status });
        }).RequireAny(Permissions.PlanningEdit, Permissions.PlanningApprove);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var p = await db.Set<PpapSubmission>().FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (p.Status == "Approved") return Validate.Problem("An approved PPAP is a quality record and can't be deleted.", 409);
            db.Remove(p); await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "ppap", id.ToString(), $"Deleted {p.Number}");
            return Results.NoContent();
        }).RequireAny(Permissions.PlanningDelete);
    }

    static async Task<string?> ApplyPpap(TorqdDb db, PpapSubmission p, PpapSave r)
    {
        if (!string.IsNullOrWhiteSpace(r.Number)) p.Number = r.Number.Trim();
        if (r.Level is { } lvl) { if (lvl is < 1 or > 5) return "Level must be 1 to 5."; p.Level = lvl; }
        if (r.Reason is not null) { if (!Reasons.Contains(r.Reason)) return $"Reason must be one of: {string.Join(", ", Reasons)}."; p.Reason = r.Reason; }
        if (r.ElementsDone is not null)
        {
            var bad = r.ElementsDone.Where(k => Elements.All(e => e.Key != k)).ToList();
            if (bad.Count > 0) return $"Unknown PPAP element: {string.Join(", ", bad)}.";
            p.ElementsDone = string.Join(',', Elements.Select(e => e.Key).Where(r.ElementsDone.Contains));
        }
        var part = await PartAsync(db, r.PartId, r.PartNumber); if (part.Err is { } e1) return e1;
        if (part.Number is null) return "Pick or type the part.";
        var cust = await CustomerAsync(db, r.CustomerId, r.CustomerName); if (cust.Err is { } e2) return e2;
        if (r.ApqpProjectId is { } aid && !await db.Set<ApqpProject>().AnyAsync(x => x.Id == aid)) return "That APQP project doesn't exist.";
        (p.PartId, p.PartNumber, p.CustomerId, p.CustomerName, p.ApqpProjectId) = (part.Id, part.Number, cust.Id, cust.Name, r.ApqpProjectId);
        p.PartRevision = Clean(r.PartRevision);
        if (r.CustomerComments is not null) p.CustomerComments = Clean(r.CustomerComments);
        return p.Number.Length > 20 ? "The number can be up to 20 characters." : null;
    }
}
