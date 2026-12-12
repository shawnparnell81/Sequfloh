using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Quality;
using Torqd.Api.Services;
using static Torqd.Api.Planning.PlanningRules;
using static Torqd.Api.Quality.QmsRules;

namespace Torqd.Api.Planning;

/// <summary>PFMEAs and control plans: header, lines, and the Draft / In review / Released / Obsolete cycle.</summary>
public static class PlanningDocEndpoints
{
    static string Like(string? q) => $"%{SystemEndpoints.EscapeLike((q ?? "").Trim())}%";

    static async Task<(Guid? Id, string? Number, string? Err)> PartAsync(TorqdDb db, Guid? id, string? typed)
    {
        if (id is not { } pid) return (null, Clean(typed), null);
        var p = await db.Parts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == pid);
        return p is null ? (null, null, "That part isn't in the Part Master.") : (pid, Clean(typed) ?? p.PartNumber, null);
    }

    public static void MapPlanningDocs(this WebApplication app)
    {
        // ================= PFMEA =================
        var f = app.MapGroup("/api/pfmea");
        f.MapGet("", async (string? status, string? q, TorqdDb db) =>
        {
            var rows = db.Set<Pfmea>().AsNoTracking().AsQueryable();
            if (status == "open") rows = rows.Where(x => x.Status != "Obsolete");
            else if (!string.IsNullOrWhiteSpace(status)) rows = rows.Where(x => x.Status == status);
            if (!string.IsNullOrWhiteSpace(q)) { var like = Like(q); rows = rows.Where(x => EF.Functions.ILike(x.Number, like, "\\") || EF.Functions.ILike(x.Title, like, "\\") || EF.Functions.ILike(x.PartNumber ?? "", like, "\\")); }
            var list = await rows.OrderByDescending(x => x.UpdatedAt).Take(1000).ToListAsync();
            var ids = list.Select(x => x.Id).ToList();
            var stats = await db.Set<PfmeaLine>().Where(l => ids.Contains(l.PfmeaId)).GroupBy(l => l.PfmeaId)
                .Select(g => new { g.Key, lines = g.Count(), high = g.Count(l => l.ActionPriority == "H"), maxRpn = g.Max(l => l.Rpn) }).ToDictionaryAsync(x => x.Key);
            return Results.Ok(list.Select(x => new { x.Id, x.Number, x.Title, x.PartNumber, x.Revision, x.Status, x.NextReview, x.UpdatedAt,
                lines = stats.GetValueOrDefault(x.Id)?.lines ?? 0, high = stats.GetValueOrDefault(x.Id)?.high ?? 0, maxRpn = stats.GetValueOrDefault(x.Id)?.maxRpn ?? 0 }));
        }).RequireAny(Permissions.PlanningView);

        f.MapGet("/{id:guid}", async (Guid id, TorqdDb db) =>
        {
            var x = await db.Set<Pfmea>().AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            if (x is null) return Results.NotFound();
            var lines = await db.Set<PfmeaLine>().AsNoTracking().Where(l => l.PfmeaId == id).OrderBy(l => l.Seq).ToListAsync();
            var plans = await db.Set<ControlPlan>().AsNoTracking().Where(c => c.PfmeaId == id).Select(c => new { c.Id, c.Number, c.Phase, c.Revision, c.Status }).ToListAsync();
            return Results.Ok(new { pfmea = x, lines, plans, next = DocMoves.GetValueOrDefault(x.Status) ?? [] });
        }).RequireAny(Permissions.PlanningView);

        f.MapPost("", async (PfmeaSave r, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var me = (await current.GetAsync())!;
            var x = new Pfmea { CreatedByName = me.DisplayName, UpdatedByName = me.DisplayName };
            if (await ApplyPfmea(db, x, r) is { } err) return Validate.Problem(err);
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync("LOCK TABLE pfmeas IN SHARE ROW EXCLUSIVE MODE");
            if (string.IsNullOrWhiteSpace(r.Number)) x.Number = NextNumber("PFMEA", LocalYear(), await db.Set<Pfmea>().Select(p => p.NumberKey).ToListAsync());
            x.NumberKey = x.Number.ToUpperInvariant();
            if (await db.Set<Pfmea>().AnyAsync(p => p.NumberKey == x.NumberKey)) return Validate.Problem("That PFMEA number is already used.", 409);
            db.Add(x); await db.SaveChangesAsync(); await tx.CommitAsync();
            await audit.RecordAsync("create", "pfmea", x.Id.ToString(), $"Created {x.Number}");
            return Results.Created($"/api/pfmea/{x.Id}", new { id = x.Id, number = x.Number });
        }).RequireAny(Permissions.PlanningEdit);

        f.MapPut("/{id:guid}", async (Guid id, PfmeaSave r, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var x = await db.Set<Pfmea>().FirstOrDefaultAsync(p => p.Id == id);
            if (x is null) return Results.NotFound();
            if (x.Status != "Draft") return Validate.Problem("Only a Draft PFMEA can be edited. Revise a released one.", 409);
            if (await ApplyPfmea(db, x, r) is { } err) return Validate.Problem(err);
            var key = x.Number.ToUpperInvariant();
            if (key != x.NumberKey && await db.Set<Pfmea>().AnyAsync(p => p.NumberKey == key && p.Id != id)) return Validate.Problem("That PFMEA number is already used.", 409);
            x.NumberKey = key; x.UpdatedAt = DateTime.UtcNow; x.UpdatedByName = (await current.GetAsync())!.DisplayName;
            PlanningSheetEndpoints.SyncPfmea(x);
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "pfmea", id.ToString(), $"Edited {x.Number}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.PlanningEdit);

        f.MapPost("/{id:guid}/lines", async (Guid id, PfmeaLineSave r, TorqdDb db, AuditTrail audit) =>
        {
            var x = await db.Set<Pfmea>().FirstOrDefaultAsync(p => p.Id == id);
            if (x is null) return Results.NotFound();
            if (x.Status != "Draft") return Validate.Problem("Only a Draft PFMEA can be changed.", 409);
            var l = new PfmeaLine { PfmeaId = id, Seq = await db.Set<PfmeaLine>().CountAsync(p => p.PfmeaId == id) + 1 };
            if (ApplyLine(l, r) is { } err) return Validate.Problem(err);
            db.Add(l); x.UpdatedAt = DateTime.UtcNow; await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "pfmea", id.ToString(), $"{x.Number}: added line {l.ProcessStep} / {l.FailureMode} (RPN {l.Rpn}, AP {l.ActionPriority})");
            return Results.Ok(new { id = l.Id, l.Rpn, l.ActionPriority, l.Classification });
        }).RequireAny(Permissions.PlanningEdit);

        f.MapPut("/{id:guid}/lines/{lid:guid}", async (Guid id, Guid lid, PfmeaLineSave r, TorqdDb db, AuditTrail audit) =>
        {
            var x = await db.Set<Pfmea>().FirstOrDefaultAsync(p => p.Id == id);
            var l = await db.Set<PfmeaLine>().FirstOrDefaultAsync(p => p.Id == lid && p.PfmeaId == id);
            if (x is null || l is null) return Results.NotFound();
            if (x.Status != "Draft") return Validate.Problem("Only a Draft PFMEA can be changed.", 409);
            if (ApplyLine(l, r) is { } err) return Validate.Problem(err);
            x.UpdatedAt = DateTime.UtcNow; await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "pfmea", id.ToString(), $"{x.Number}: edited line {l.FailureMode} (RPN {l.Rpn}, AP {l.ActionPriority})");
            return Results.Ok(new { id = l.Id, l.Rpn, l.ActionPriority, l.Classification });
        }).RequireAny(Permissions.PlanningEdit);

        f.MapDelete("/{id:guid}/lines/{lid:guid}", async (Guid id, Guid lid, TorqdDb db) =>
        {
            var x = await db.Set<Pfmea>().FirstOrDefaultAsync(p => p.Id == id);
            var l = await db.Set<PfmeaLine>().FirstOrDefaultAsync(p => p.Id == lid && p.PfmeaId == id);
            if (x is null || l is null) return Results.NotFound();
            if (x.Status != "Draft") return Validate.Problem("Only a Draft PFMEA can be changed.", 409);
            db.Remove(l); await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAny(Permissions.PlanningDelete);

        f.MapPost("/{id:guid}/status", async (Guid id, StatusMove r, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var x = await db.Set<Pfmea>().FirstOrDefaultAsync(p => p.Id == id);
            if (x is null) return Results.NotFound();
            if (r.Status is "Released" or "Obsolete" && !(await current.PermissionsAsync()).Contains(Permissions.PlanningApprove))
                return Validate.Problem("Releasing or obsoleting needs the Approve planning permission.", 403);
            if ((x.Status == "Released" || r.Status == "Obsolete") && string.IsNullOrWhiteSpace(r.Reason)) return Validate.Problem("Type the reason.");
            var lines = await db.Set<PfmeaLine>().AsNoTracking().Where(l => l.PfmeaId == id).ToListAsync();
            if (PfmeaBlock(x, lines, r.Status) is { } why) return Validate.Problem(why, 409);
            var me = (await current.GetAsync())!;
            var from = x.Status;
            if (from == "Released" && r.Status == "Draft") { x.Revision = NextRevision(x.Revision); x.ReleasedAt = null; x.ReleasedByName = null; }
            if (r.Status == "Released") { x.ReleasedAt = DateTime.UtcNow; x.ReleasedByName = me.DisplayName; }
            x.Status = r.Status; x.UpdatedAt = DateTime.UtcNow; x.UpdatedByName = me.DisplayName;
            PlanningSheetEndpoints.SyncPfmea(x);
            await db.SaveChangesAsync();
            await audit.RecordAsync("status", "pfmea", id.ToString(), $"{x.Number} rev {x.Revision}: {from} → {x.Status}{(string.IsNullOrWhiteSpace(r.Reason) ? "" : $" ({r.Reason.Trim()})")}");
            return Results.Ok(new { status = x.Status, revision = x.Revision });
        }).RequireAny(Permissions.PlanningEdit, Permissions.PlanningApprove);

        f.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var x = await db.Set<Pfmea>().FirstOrDefaultAsync(p => p.Id == id);
            if (x is null) return Results.NotFound();
            if (x.Status != "Draft" || x.ReleasedAt is not null) return Validate.Problem("Only a never-released Draft PFMEA can be deleted. Obsolete it instead.", 409);
            db.Remove(x); await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "pfmea", id.ToString(), $"Deleted {x.Number}");
            return Results.NoContent();
        }).RequireAny(Permissions.PlanningDelete);

        // ================= Control plans =================
        var c = app.MapGroup("/api/control-plans");
        c.MapGet("", async (string? status, string? q, TorqdDb db) =>
        {
            var rows = db.Set<ControlPlan>().AsNoTracking().AsQueryable();
            if (status == "open") rows = rows.Where(x => x.Status != "Obsolete");
            else if (!string.IsNullOrWhiteSpace(status)) rows = rows.Where(x => x.Status == status);
            if (!string.IsNullOrWhiteSpace(q)) { var like = Like(q); rows = rows.Where(x => EF.Functions.ILike(x.Number, like, "\\") || EF.Functions.ILike(x.Title, like, "\\") || EF.Functions.ILike(x.PartNumber ?? "", like, "\\")); }
            var list = await rows.OrderByDescending(x => x.UpdatedAt).Take(1000).ToListAsync();
            var ids = list.Select(x => x.Id).ToList();
            var counts = await db.Set<ControlPlanLine>().Where(l => ids.Contains(l.ControlPlanId)).GroupBy(l => l.ControlPlanId).Select(g => new { g.Key, n = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.n);
            return Results.Ok(list.Select(x => new { x.Id, x.Number, x.Title, x.PartNumber, x.Phase, x.Revision, x.Status, x.UpdatedAt, lines = counts.GetValueOrDefault(x.Id) }));
        }).RequireAny(Permissions.PlanningView);

        c.MapGet("/{id:guid}", async (Guid id, TorqdDb db) =>
        {
            var x = await db.Set<ControlPlan>().AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            if (x is null) return Results.NotFound();
            var lines = await db.Set<ControlPlanLine>().AsNoTracking().Where(l => l.ControlPlanId == id).OrderBy(l => l.Seq).ToListAsync();
            var pfmea = x.PfmeaId is { } pid ? await db.Set<Pfmea>().AsNoTracking().Where(p => p.Id == pid).Select(p => new { p.Id, p.Number, p.Revision, p.Status }).FirstOrDefaultAsync() : null;
            var pfmeaLines = x.PfmeaId is { } pid2 ? await db.Set<PfmeaLine>().AsNoTracking().Where(l => l.PfmeaId == pid2).OrderBy(l => l.Seq).ToListAsync() : [];
            var covered = lines.Where(l => l.PfmeaLineId is not null).Select(l => l.PfmeaLineId!.Value).ToHashSet();
            var gaps = pfmeaLines.Where(p => (p.Classification is "SC" or "CC" || p.ActionPriority == "H") && !covered.Contains(p.Id))
                .Select(p => new { p.Id, p.ProcessStep, p.FailureMode, p.Classification, p.ActionPriority });
            return Results.Ok(new { plan = x, lines, pfmea, pfmeaLines = pfmeaLines.Select(p => new { p.Id, p.ProcessStep, p.FailureMode, p.Classification, p.ActionPriority }), gaps, next = DocMoves.GetValueOrDefault(x.Status) ?? [] });
        }).RequireAny(Permissions.PlanningView);

        c.MapPost("", async (CpSave r, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var me = (await current.GetAsync())!;
            var x = new ControlPlan { CreatedByName = me.DisplayName, UpdatedByName = me.DisplayName };
            if (await ApplyPlan(db, x, r) is { } err) return Validate.Problem(err);
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync("LOCK TABLE control_plans IN SHARE ROW EXCLUSIVE MODE");
            if (string.IsNullOrWhiteSpace(r.Number)) x.Number = NextNumber("CP", LocalYear(), await db.Set<ControlPlan>().Select(p => p.NumberKey).ToListAsync());
            x.NumberKey = x.Number.ToUpperInvariant();
            if (await db.Set<ControlPlan>().AnyAsync(p => p.NumberKey == x.NumberKey)) return Validate.Problem("That control plan number is already used.", 409);
            db.Add(x); await db.SaveChangesAsync(); await tx.CommitAsync();
            await audit.RecordAsync("create", "control-plan", x.Id.ToString(), $"Created {x.Number}");
            return Results.Created($"/api/control-plans/{x.Id}", new { id = x.Id, number = x.Number });
        }).RequireAny(Permissions.PlanningEdit);

        c.MapPut("/{id:guid}", async (Guid id, CpSave r, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var x = await db.Set<ControlPlan>().FirstOrDefaultAsync(p => p.Id == id);
            if (x is null) return Results.NotFound();
            if (x.Status != "Draft") return Validate.Problem("Only a Draft control plan can be edited. Revise a released one.", 409);
            if (await ApplyPlan(db, x, r) is { } err) return Validate.Problem(err);
            var key = x.Number.ToUpperInvariant();
            if (key != x.NumberKey && await db.Set<ControlPlan>().AnyAsync(p => p.NumberKey == key && p.Id != id)) return Validate.Problem("That control plan number is already used.", 409);
            x.NumberKey = key; x.UpdatedAt = DateTime.UtcNow; x.UpdatedByName = (await current.GetAsync())!.DisplayName;
            PlanningSheetEndpoints.SyncCp(x);
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "control-plan", id.ToString(), $"Edited {x.Number}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.PlanningEdit);

        c.MapPost("/{id:guid}/lines", async (Guid id, CpLineSave r, TorqdDb db, AuditTrail audit) =>
        {
            var x = await db.Set<ControlPlan>().FirstOrDefaultAsync(p => p.Id == id);
            if (x is null) return Results.NotFound();
            if (x.Status != "Draft") return Validate.Problem("Only a Draft control plan can be changed.", 409);
            var l = new ControlPlanLine { ControlPlanId = id, Seq = await db.Set<ControlPlanLine>().CountAsync(p => p.ControlPlanId == id) + 1 };
            if (await ApplyCpLine(db, x, l, r) is { } err) return Validate.Problem(err);
            db.Add(l); x.UpdatedAt = DateTime.UtcNow; await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "control-plan", id.ToString(), $"{x.Number}: added {l.OperationNo} {l.Characteristic}");
            return Results.Ok(new { id = l.Id, l.SpecialCharacteristic });
        }).RequireAny(Permissions.PlanningEdit);

        c.MapPut("/{id:guid}/lines/{lid:guid}", async (Guid id, Guid lid, CpLineSave r, TorqdDb db) =>
        {
            var x = await db.Set<ControlPlan>().FirstOrDefaultAsync(p => p.Id == id);
            var l = await db.Set<ControlPlanLine>().FirstOrDefaultAsync(p => p.Id == lid && p.ControlPlanId == id);
            if (x is null || l is null) return Results.NotFound();
            if (x.Status != "Draft") return Validate.Problem("Only a Draft control plan can be changed.", 409);
            if (await ApplyCpLine(db, x, l, r) is { } err) return Validate.Problem(err);
            x.UpdatedAt = DateTime.UtcNow; await db.SaveChangesAsync();
            return Results.Ok(new { id = l.Id, l.SpecialCharacteristic });
        }).RequireAny(Permissions.PlanningEdit);

        c.MapDelete("/{id:guid}/lines/{lid:guid}", async (Guid id, Guid lid, TorqdDb db) =>
        {
            var x = await db.Set<ControlPlan>().FirstOrDefaultAsync(p => p.Id == id);
            var l = await db.Set<ControlPlanLine>().FirstOrDefaultAsync(p => p.Id == lid && p.ControlPlanId == id);
            if (x is null || l is null) return Results.NotFound();
            if (x.Status != "Draft") return Validate.Problem("Only a Draft control plan can be changed.", 409);
            db.Remove(l); await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAny(Permissions.PlanningDelete);

        c.MapPost("/{id:guid}/status", async (Guid id, StatusMove r, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var x = await db.Set<ControlPlan>().FirstOrDefaultAsync(p => p.Id == id);
            if (x is null) return Results.NotFound();
            if (r.Status is "Released" or "Obsolete" && !(await current.PermissionsAsync()).Contains(Permissions.PlanningApprove))
                return Validate.Problem("Releasing or obsoleting needs the Approve planning permission.", 403);
            if ((x.Status == "Released" || r.Status == "Obsolete") && string.IsNullOrWhiteSpace(r.Reason)) return Validate.Problem("Type the reason.");
            var lines = await db.Set<ControlPlanLine>().AsNoTracking().Where(l => l.ControlPlanId == id).ToListAsync();
            var pfLines = x.PfmeaId is { } pid ? await db.Set<PfmeaLine>().AsNoTracking().Where(l => l.PfmeaId == pid).ToListAsync() : [];
            if (ControlPlanBlock(x, lines, pfLines, r.Status) is { } why) return Validate.Problem(why, 409);
            var me = (await current.GetAsync())!;
            var from = x.Status;
            if (from == "Released" && r.Status == "Draft") { x.Revision = NextRevision(x.Revision); x.ReleasedAt = null; x.ReleasedByName = null; }
            if (r.Status == "Released") { x.ReleasedAt = DateTime.UtcNow; x.ReleasedByName = me.DisplayName; }
            x.Status = r.Status; x.UpdatedAt = DateTime.UtcNow; x.UpdatedByName = me.DisplayName;
            PlanningSheetEndpoints.SyncCp(x);
            await db.SaveChangesAsync();
            await audit.RecordAsync("status", "control-plan", id.ToString(), $"{x.Number} rev {x.Revision}: {from} → {x.Status}{(string.IsNullOrWhiteSpace(r.Reason) ? "" : $" ({r.Reason.Trim()})")}");
            return Results.Ok(new { status = x.Status, revision = x.Revision });
        }).RequireAny(Permissions.PlanningEdit, Permissions.PlanningApprove);

        c.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var x = await db.Set<ControlPlan>().FirstOrDefaultAsync(p => p.Id == id);
            if (x is null) return Results.NotFound();
            if (x.Status != "Draft" || x.ReleasedAt is not null) return Validate.Problem("Only a never-released Draft control plan can be deleted. Obsolete it instead.", 409);
            db.Remove(x); await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "control-plan", id.ToString(), $"Deleted {x.Number}");
            return Results.NoContent();
        }).RequireAny(Permissions.PlanningDelete);
    }

    static async Task<string?> ApplyPfmea(TorqdDb db, Pfmea x, PfmeaSave r)
    {
        if (!string.IsNullOrWhiteSpace(r.Number)) x.Number = r.Number.Trim();
        if (r.Title is not null) x.Title = r.Title.Trim();
        if (string.IsNullOrWhiteSpace(x.Title)) return "Type a title.";
        var part = await PartAsync(db, r.PartId, r.PartNumber); if (part.Err is { } e) return e;
        if (part.Number is null) return "Pick or type the part.";
        (x.PartId, x.PartNumber) = (part.Id, part.Number);
        x.Team = Clean(r.Team); x.NextReview = r.NextReview;
        return x.Number.Length > 20 ? "The number can be up to 20 characters." : null;
    }

    static string? ApplyLine(PfmeaLine l, PfmeaLineSave r)
    {
        if (string.IsNullOrWhiteSpace(r.ProcessStep) || string.IsNullOrWhiteSpace(r.FailureMode) || string.IsNullOrWhiteSpace(r.Effect) || string.IsNullOrWhiteSpace(r.Cause))
            return "Process step, failure mode, effect and cause are needed.";
        l.ProcessStep = r.ProcessStep.Trim(); l.Function = Clean(r.Function); l.FailureMode = r.FailureMode.Trim(); l.Effect = r.Effect.Trim();
        l.Severity = r.Severity; l.Classification = Clean(r.Classification) ?? "none"; l.Cause = r.Cause.Trim();
        l.PreventionControls = Clean(r.PreventionControls); l.Occurrence = r.Occurrence; l.DetectionControls = Clean(r.DetectionControls); l.Detection = r.Detection;
        l.RecommendedAction = Clean(r.RecommendedAction); l.Responsible = Clean(r.Responsible); l.TargetDate = r.TargetDate; l.ActionTaken = Clean(r.ActionTaken);
        return Score(l);
    }

    static async Task<string?> ApplyPlan(TorqdDb db, ControlPlan x, CpSave r)
    {
        if (!string.IsNullOrWhiteSpace(r.Number)) x.Number = r.Number.Trim();
        if (r.Title is not null) x.Title = r.Title.Trim();
        if (string.IsNullOrWhiteSpace(x.Title)) return "Type a title.";
        var part = await PartAsync(db, r.PartId, r.PartNumber); if (part.Err is { } e) return e;
        if (part.Number is null) return "Pick or type the part.";
        if (r.PfmeaId is { } pid && !await db.Set<Pfmea>().AnyAsync(p => p.Id == pid)) return "That PFMEA doesn't exist.";
        if (r.Phase is not null && r.Phase is not ("Prototype" or "Pre-launch" or "Production")) return "Phase must be Prototype, Pre-launch or Production.";
        (x.PartId, x.PartNumber, x.PfmeaId) = (part.Id, part.Number, r.PfmeaId);
        if (r.Phase is not null) x.Phase = r.Phase;
        x.KeyContact = Clean(r.KeyContact); x.ProcessFlowReference = Clean(r.ProcessFlowReference);
        return x.Number.Length > 20 ? "The number can be up to 20 characters." : null;
    }

    static async Task<string?> ApplyCpLine(TorqdDb db, ControlPlan plan, ControlPlanLine l, CpLineSave r)
    {
        if (new[] { r.OperationNo, r.ProcessStep, r.Characteristic, r.Specification, r.MeasurementMethod, r.SampleSize, r.Frequency, r.ReactionPlan }.Any(string.IsNullOrWhiteSpace))
            return "Operation, process step, characteristic, specification, measurement method, sample size, frequency and reaction plan are needed.";
        if (r.Lsl is { } lo && r.Usl is { } hi && lo >= hi) return "The lower limit must be less than the upper limit.";
        var type = Clean(r.CharacteristicType) ?? "Product";
        if (type is not ("Product" or "Process")) return "Characteristic type must be Product or Process.";
        var special = Clean(r.SpecialCharacteristic) ?? "none";
        if (special is not ("none" or "SC" or "CC")) return "Special characteristic must be none, SC or CC.";
        if (r.PfmeaLineId is { } plid)
        {
            var pl = await db.Set<PfmeaLine>().AsNoTracking().FirstOrDefaultAsync(p => p.Id == plid);
            if (pl is null || pl.PfmeaId != plan.PfmeaId) return "That PFMEA line isn't on this control plan's PFMEA.";
            if (pl.Classification is "SC" or "CC" && special == "none") special = pl.Classification;
        }
        l.OperationNo = r.OperationNo.Trim(); l.ProcessStep = r.ProcessStep.Trim(); l.MachineTooling = Clean(r.MachineTooling);
        l.Characteristic = r.Characteristic.Trim(); l.CharacteristicType = type; l.SpecialCharacteristic = special; l.Specification = r.Specification.Trim();
        l.Lsl = r.Lsl; l.Usl = r.Usl; l.MeasurementMethod = r.MeasurementMethod.Trim(); l.SampleSize = r.SampleSize.Trim(); l.Frequency = r.Frequency.Trim();
        l.ControlMethod = Clean(r.ControlMethod); l.ReactionPlan = r.ReactionPlan.Trim(); l.Responsible = Clean(r.Responsible); l.PfmeaLineId = r.PfmeaLineId;
        return null;
    }
}
