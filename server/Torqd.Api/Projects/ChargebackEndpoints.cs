using System.Security.Cryptography;
using System.Text;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Files;
using Torqd.Api.Services;

namespace Torqd.Api.Projects;

public record CbLinkSave(Guid WorkOrderId, bool Excluded);
public record CbPartSave(string PartNumber, string? Description, decimal Quantity, decimal? UnitCost);
public record CbCostSave(string Description, decimal Amount);
public record ChargebackSave(
    string Title, string Scope, Guid? ProjectId, bool IncludeProjectTime, DateTime? PeriodStart, DateTime? PeriodEnd, string? PeriodLabel,
    Guid? FilterTypeId, Guid? FilterLineId, List<CbLinkSave>? Links,
    string? Supplier, string? SupplierReference, string? WorkOrderNumber, string? PartNumber, string? PartDescription, string? TaskDescription,
    string? Result, int? QuantityInspected, int? QuantityBad, decimal? HourlyRate, string? DiscoveryMethod, string? SupplierPartNumber,
    string? LotCodes, string? RootCause, string? CorrectiveAction, string? Notes, List<string>? Sections, List<CbPartSave>? Parts, List<CbCostSave>? Costs);
public record CbReason(string? Reason);

/// <summary>The sections someone can tick for the screen, print/PDF and Excel. Which are on by default comes from Sequfloh.</summary>
public static class CbSections
{
    public static readonly string[] OnByDefault = ["details", "job", "part", "task", "result", "hours", "linked", "parts", "findings", "rootcause", "corrective", "workers", "crew", "bytech", "notes", "summary", "signoff"];
    public static readonly string[] OffByDefault = ["timelog", "tests", "attachments", "photos", "p_hours", "p_type", "p_line", "p_person", "p_counts", "p_detail"];
    public static readonly HashSet<string> All = OnByDefault.Concat(OffByDefault).ToHashSet();
    /// <summary>The order of the sections on screen, print and Excel. "eightd" has no tick box: like Sequfloh, the 8D report files show whenever the linked orders have them.</summary>
    public static readonly string[] Order = [.. OnByDefault.TakeWhile(k => k != "notes"), "eightd", .. OnByDefault.SkipWhile(k => k != "notes"), .. OffByDefault];
}

/// <summary>Chargeback reports with Sequfloh's rules (docs/chargeback-rules.md).</summary>
public static class ChargebackEndpoints
{
    public static void MapChargebacks(this WebApplication app)
    {
        var g = app.MapGroup("/api/chargebacks");

        g.MapGet("", async (string? status, string? q, Guid? projectId, TorqdDb db) =>
        {
            var c = db.Chargebacks.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(status)) c = c.Where(x => x.Status == status);
            if (projectId is { } p) c = c.Where(x => x.ProjectId == p);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                var like = $"%{SystemEndpoints.EscapeLike(term)}%";
                var n = int.TryParse(term.Replace("Chargeback", "", StringComparison.OrdinalIgnoreCase).Trim(), out var num) ? num : -1;
                c = c.Where(x => x.Seq == n || EF.Functions.ILike(x.Title, like, "\\") || EF.Functions.ILike(x.Supplier ?? "", like, "\\") || EF.Functions.ILike(x.WorkOrderNumber ?? "", like, "\\")
                    || EF.Functions.ILike(x.PartNumber ?? "", like, "\\") || db.ChargebackLinks.Any(l => l.ReportId == x.Id && db.WorkOrders.Any(w => w.Id == l.WorkOrderId && EF.Functions.ILike(w.Number, like, "\\"))));
            }
            var list = await c.OrderByDescending(x => x.Seq).Take(1000).Select(x => new
            {
                x.Id, x.Seq, x.Title, x.Scope, x.Supplier, x.WorkOrderNumber, x.PartNumber, x.TotalHours, x.Total, x.Status, x.CreatedAt, x.CreatedByName, x.TotalledAt,
                projectName = db.Projects.Where(p => p.Id == x.ProjectId).Select(p => p.Name).FirstOrDefault(), x.PeriodLabel,
                orders = db.ChargebackLinks.Count(l => l.ReportId == x.Id && !l.Excluded),
                firstOrder = db.ChargebackLinks.Where(l => l.ReportId == x.Id && !l.Excluded).OrderBy(l => l.Seq).Join(db.WorkOrders, l => l.WorkOrderId, w => w.Id, (l, w) => w.Number).FirstOrDefault(),
            }).ToListAsync();
            return Results.Ok(list);
        }).RequireAny(Permissions.ChargebacksView);

        // Orders that can be linked into a report.
        g.MapGet("/wo-lookup", async (string? q, TorqdDb db) =>
        {
            var w = db.WorkOrders.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{SystemEndpoints.EscapeLike(q.Trim())}%";
                w = w.Where(x => EF.Functions.ILike(x.Number, like, "\\") || EF.Functions.ILike(x.Title, like, "\\") || EF.Functions.ILike(x.PartNumber ?? "", like, "\\"));
            }
            return Results.Ok(await w.OrderByDescending(x => x.CreatedAt).Take(30)
                .Select(x => new { x.Id, x.Number, x.Title, x.Status, x.PartNumber, x.PartDescription, x.Customer, projectName = db.Projects.Where(p => p.Id == x.ProjectId).Select(p => p.Name).FirstOrDefault() }).ToListAsync());
        }).RequireAny(Permissions.ChargebacksEdit);

        // Lists for the period filters (types and product lines) without needing those modules' permissions.
        g.MapGet("/filters", async (TorqdDb db) => Results.Ok(new
        {
            types = await db.WorkOrderTypes.AsNoTracking().OrderBy(t => t.SortOrder).Select(t => new { t.Id, t.Name }).ToListAsync(),
            lines = await db.ProductLines.AsNoTracking().OrderBy(l => l.NameKey).Select(l => new { l.Id, l.Name }).ToListAsync(),
            projects = await db.Projects.AsNoTracking().OrderBy(p => p.NameKey).Select(p => new { p.Id, p.Name, p.Status }).ToListAsync(),
        })).RequireAny(Permissions.ChargebacksView, Permissions.ChargebacksEdit);

        g.MapGet("/{id:guid}", async (Guid id, TorqdDb db) =>
        {
            var r = await db.Chargebacks.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            return r is null ? Results.NotFound() : Results.Ok(await DetailAsync(db, r));
        }).RequireAny(Permissions.ChargebacksView);

        g.MapPost("", async (ChargebackSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            if (await CheckAsync(db, req) is { } err) return Validate.Problem(err);
            var me = (await current.GetAsync())!;
            var r = new ChargebackReport { CreatedById = me.Id, CreatedByName = me.DisplayName, UpdatedByName = me.DisplayName };
            Apply(r, req);
            r.Sections = string.Join(",", req.Sections is null ? CbSections.OnByDefault : req.Sections.Where(CbSections.All.Contains).Distinct());
            var links = req.Links ?? [];
            if (r.Scope == ChargebackScope.Project && req.Links is null)
                links = await db.WorkOrders.Where(w => w.ProjectId == r.ProjectId).OrderBy(w => w.CreatedAt).Select(w => new CbLinkSave(w.Id, false)).ToListAsync();
            var costs = req.Costs;
            // A report built from a project starts with the project's cost lines (editable on the report).
            if (r.Scope == ChargebackScope.Project && costs is null)
                costs = await db.ProjectCosts.Where(c => c.ProjectId == r.ProjectId).OrderBy(c => c.Seq).Select(c => new CbCostSave(c.Description, c.Amount)).ToListAsync();

            await using var tx = await db.Database.BeginTransactionAsync();
            r.Seq = (await db.Chargebacks.MaxAsync(x => (int?)x.Seq) ?? 0) + 1;
            db.Chargebacks.Add(r);
            await db.SaveChangesAsync();
            await WriteLinesAsync(db, r.Id, links, req.Parts ?? [], costs ?? []);
            await TotalAsync(db, r);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await audit.RecordAsync("create", "chargeback", r.Id.ToString(), $"Created chargeback {r.Seq} {r.Title}");
            return Results.Created($"/api/chargebacks/{r.Id}", new { id = r.Id, seq = r.Seq });
        }).RequireAny(Permissions.ChargebacksEdit);

        g.MapPut("/{id:guid}", async (Guid id, ChargebackSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var r = await db.Chargebacks.FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            if (r.Status == ChargebackStatus.Cancelled) return Validate.Problem("Reopen the report before editing it.", 409);
            if (await CheckAsync(db, req) is { } err) return Validate.Problem(err);
            Apply(r, req);
            if (req.Sections is not null) r.Sections = string.Join(",", req.Sections.Where(CbSections.All.Contains).Distinct());
            await using var tx = await db.Database.BeginTransactionAsync();
            var links = req.Links ?? await db.ChargebackLinks.Where(l => l.ReportId == id).OrderBy(l => l.Seq).Select(l => new CbLinkSave(l.WorkOrderId, l.Excluded)).ToListAsync();
            var parts = req.Parts ?? await db.ChargebackParts.Where(l => l.ReportId == id).OrderBy(l => l.Seq).Select(l => new CbPartSave(l.PartNumber, l.Description, l.Quantity, l.UnitCost)).ToListAsync();
            var costs = req.Costs ?? await db.ChargebackCosts.Where(l => l.ReportId == id).OrderBy(l => l.Seq).Select(l => new CbCostSave(l.Description, l.Amount)).ToListAsync();
            await db.ChargebackLinks.Where(l => l.ReportId == id).ExecuteDeleteAsync();
            await db.ChargebackParts.Where(l => l.ReportId == id).ExecuteDeleteAsync();
            await db.ChargebackCosts.Where(l => l.ReportId == id).ExecuteDeleteAsync();
            await WriteLinesAsync(db, id, links, parts, costs);
            r.UpdatedAt = DateTime.UtcNow; r.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await TotalAsync(db, r);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await audit.RecordAsync("edit", "chargeback", id.ToString(), $"Edited chargeback {r.Seq}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.ChargebacksEdit);

        // Re-total from the linked orders as they are now ("Time changed, regenerate").
        g.MapPost("/{id:guid}/regenerate", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var r = await db.Chargebacks.FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            if (r.Status == ChargebackStatus.Cancelled) return Validate.Problem("Reopen the report before regenerating it.", 409);
            await TotalAsync(db, r);
            r.UpdatedAt = DateTime.UtcNow; r.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "chargeback", id.ToString(), $"Regenerated chargeback {r.Seq}");
            return Results.Ok(new { id, r.TotalHours, r.Total });
        }).RequireAny(Permissions.ChargebacksEdit);

        g.MapPost("/{id:guid}/cancel", async (Guid id, CbReason req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var r = await db.Chargebacks.FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            if (r.Status == ChargebackStatus.Cancelled) return Validate.Problem("This report is already cancelled.", 409);
            if (Validate.Required(req.Reason, "Reason", 500) is { } err) return Validate.Problem(err);
            var me = (await current.GetAsync())!;
            r.Status = ChargebackStatus.Cancelled; r.CancelledAt = DateTime.UtcNow; r.CancelledByName = me.DisplayName; r.CancelReason = req.Reason!.Trim();
            r.UpdatedAt = DateTime.UtcNow; r.UpdatedByName = me.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("cancel", "chargeback", id.ToString(), $"Cancelled chargeback {r.Seq}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.ChargebacksEdit);

        g.MapPost("/{id:guid}/reopen", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var r = await db.Chargebacks.FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            if (r.Status != ChargebackStatus.Cancelled) return Validate.Problem("This report isn't cancelled.", 409);
            r.Status = ChargebackStatus.Active; r.CancelledAt = null; r.CancelledByName = null; r.CancelReason = null;
            r.UpdatedAt = DateTime.UtcNow; r.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("reopen", "chargeback", id.ToString(), $"Reopened chargeback {r.Seq}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.ChargebacksEdit);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var r = await db.Chargebacks.FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            db.Chargebacks.Remove(r);
            await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "chargeback", id.ToString(), $"Deleted chargeback {r.Seq} {r.Title}");
            return Results.NoContent();
        }).RequireAny(Permissions.ChargebacksDelete);

        // A photo, attachment, tester or 8D file of a linked order, for the chargeback screen and print. Only files of the report's own included orders.
        g.MapGet("/{id:guid}/files/{fid:guid}", async (Guid id, Guid fid, bool? inline, TorqdDb db, IFileStore store, HttpResponse response, CancellationToken ct) =>
        {
            var r = await db.Chargebacks.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (r is null) return Results.NotFound();
            var saved = await db.ChargebackLinks.AsNoTracking().Where(l => l.ReportId == id).OrderBy(l => l.Seq).Select(l => new CbLinkSave(l.WorkOrderId, l.Excluded)).ToListAsync(ct);
            var live = await GatherAsync(db, r, saved);
            var f = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == fid && x.Scope == FileScope.WorkOrder && x.WorkOrderId != null && live.Included.Contains(x.WorkOrderId.Value) && x.ArchivedAt == null, ct);
            if (f is null) return Results.NotFound();
            var v = await db.FileVersions.AsNoTracking().FirstOrDefaultAsync(x => x.FileId == fid && x.Number == f.CurrentVersion, ct);
            if (v is null) return Results.NotFound();
            return inline == true ? await FileServing.InlineAsync(f.Name, f.ContentType, v.StorageKey, store, response, ct) : Results.File(await store.OpenReadAsync(v.StorageKey, ct), f.ContentType, f.Name);
        }).RequireAny(Permissions.ChargebacksView);

        g.MapGet("/{id:guid}/export", async (Guid id, TorqdDb db) =>
        {
            var r = await db.Chargebacks.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            var d = await BuildAsync(db, r);
            return Results.File(Excel(r, d), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Chargeback {r.Seq} - {ProjectEndpoints.SafeName(r.Title)}.xlsx");
        }).RequireAny(Permissions.ChargebacksView);
    }

    // ---------- Totals ----------

    public record Gathered(RollupResult Rollup, List<CbLinkSave> Links, List<Guid> Included, string Fingerprint);

    /// <summary>
    /// Works out which orders the report covers and their time, from the data as it is now.
    /// Project reports pick up every order in the project (new ones come in included); period reports pick up every matching order with time in the period.
    /// </summary>
    public static async Task<Gathered> GatherAsync(TorqdDb db, ChargebackReport r, List<CbLinkSave> saved)
    {
        var links = saved.ToList();
        if (r.Scope == ChargebackScope.Project && r.ProjectId is { } pid)
        {
            var inProject = await db.WorkOrders.AsNoTracking().Where(w => w.ProjectId == pid).OrderBy(w => w.CreatedAt).Select(w => w.Id).ToListAsync();
            links = links.Where(l => inProject.Contains(l.WorkOrderId)).ToList();
            links.AddRange(inProject.Where(w => links.All(l => l.WorkOrderId != w)).Select(w => new CbLinkSave(w, false)));
        }
        else if (r.Scope == ChargebackScope.Period && r.PeriodStart is { } ps && r.PeriodEnd is { } pe)
        {
            var w = db.WorkOrders.AsNoTracking().AsQueryable();
            if (r.FilterTypeId is { } t) w = w.Where(x => x.TypeId == t);
            if (r.FilterLineId is { } l) w = w.Where(x => x.ProductLineId == l);
            if (r.ProjectId is { } p) w = w.Where(x => x.ProjectId == p);
            var matching = await w.Where(x => db.TimeEntries.Any(e => e.WorkOrderId == x.Id && e.StartedAt < pe && (e.EndedAt ?? DateTime.MaxValue) > ps)
                    || db.CrewSessions.Any(c => c.WorkOrderId == x.Id && c.StartedAt >= ps && c.StartedAt < pe))
                .OrderBy(x => x.Number).Select(x => x.Id).ToListAsync();
            links = matching.Select(m => new CbLinkSave(m, saved.Any(s => s.WorkOrderId == m && s.Excluded))).ToList();
        }
        var included = links.Where(l => !l.Excluded).Select(l => l.WorkOrderId).ToList();
        var timeQ = db.TimeEntries.AsNoTracking().Where(t => t.WorkOrderId != null && included.Contains(t.WorkOrderId.Value));
        var crewQ = db.CrewSessions.AsNoTracking().Where(c => c.WorkOrderId != null && included.Contains(c.WorkOrderId.Value));
        if (r.Scope == ChargebackScope.Project && r.IncludeProjectTime && r.ProjectId is { } pj)
        {
            timeQ = db.TimeEntries.AsNoTracking().Where(t => (t.WorkOrderId != null && included.Contains(t.WorkOrderId.Value)) || t.ProjectId == pj);
            crewQ = db.CrewSessions.AsNoTracking().Where(c => (c.WorkOrderId != null && included.Contains(c.WorkOrderId.Value)) || c.ProjectId == pj);
        }
        DateTime? from = null, to = null;
        if (r.Scope == ChargebackScope.Period) { from = r.PeriodStart; to = r.PeriodEnd; timeQ = timeQ.Where(t => t.StartedAt < to && (t.EndedAt ?? DateTime.MaxValue) > from); }
        var time = await timeQ.Select(t => new TimeRow(t.Id, t.UserId, t.UserName, t.WorkOrderId, t.ProjectId, t.StartedAt, t.EndedAt, t.UpdatedAt, t.Source)).ToListAsync();
        var crew = await crewQ.Select(c => new CrewRow(c.Id, c.WorkOrderId, c.ProjectId, c.StartedAt, c.EndedAt, c.PausedMinutes, c.CrewSize, c.Lead, c.Note)).ToListAsync();
        var roll = Rollup.Compute(time, crew, from, to);
        var fp = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(roll.Fingerprint + "|" + string.Join(",", included.OrderBy(x => x)) + "|" + r.IncludeProjectTime)))[..32];
        return new Gathered(roll, links, included, fp);
    }

    /// <summary>Re-totals hours, personnel, dates and money from the linked orders, and records the time fingerprint.</summary>
    private static async Task TotalAsync(TorqdDb db, ChargebackReport r)
    {
        var saved = await db.ChargebackLinks.Where(l => l.ReportId == r.Id).OrderBy(l => l.Seq).Select(l => new CbLinkSave(l.WorkOrderId, l.Excluded)).ToListAsync();
        var g = await GatherAsync(db, r, saved);
        if (r.Scope is ChargebackScope.Project or ChargebackScope.Period && !saved.Select(s => (s.WorkOrderId, s.Excluded)).SequenceEqual(g.Links.Select(s => (s.WorkOrderId, s.Excluded))))
        {
            await db.ChargebackLinks.Where(l => l.ReportId == r.Id).ExecuteDeleteAsync();
            for (var i = 0; i < g.Links.Count; i++) db.ChargebackLinks.Add(new ChargebackLink { ReportId = r.Id, WorkOrderId = g.Links[i].WorkOrderId, Excluded = g.Links[i].Excluded, Seq = i + 1 });
        }
        var parts = await db.ChargebackParts.Where(p => p.ReportId == r.Id).Select(p => new { p.Quantity, p.UnitCost }).ToListAsync();
        var parts2 = parts.Select(p => (p.Quantity, p.UnitCost)).ToList();
        parts2.AddRange(db.ChangeTracker.Entries<ChargebackPart>().Where(e => e.State == EntityState.Added && e.Entity.ReportId == r.Id).Select(e => (e.Entity.Quantity, e.Entity.UnitCost)));
        var others = await db.ChargebackCosts.Where(c => c.ReportId == r.Id).Select(c => c.Amount).ToListAsync();
        others.AddRange(db.ChangeTracker.Entries<ChargebackCost>().Where(e => e.State == EntityState.Added && e.Entity.ReportId == r.Id).Select(e => e.Entity.Amount));
        var m = Rollup.Costs(g.Rollup.TotalHours, r.HourlyRate, parts2, others);
        r.CrewHours = g.Rollup.CrewHours; r.PeopleHours = g.Rollup.PeopleHours; r.TotalHours = g.Rollup.TotalHours; r.Personnel = g.Rollup.Personnel;
        r.DateFrom = g.Rollup.DateFrom; r.DateTo = g.Rollup.DateTo;
        r.LaborCost = m.Labor; r.PartsCost = m.Parts; r.OtherCost = m.Other; r.Total = m.Total;
        r.TimeFingerprint = g.Fingerprint; r.TotalledAt = DateTime.UtcNow;
    }

    private static async Task WriteLinesAsync(TorqdDb db, Guid id, List<CbLinkSave> links, List<CbPartSave> parts, List<CbCostSave> costs)
    {
        var seen = new HashSet<Guid>();
        var i = 0;
        foreach (var l in links.Where(l => seen.Add(l.WorkOrderId))) db.ChargebackLinks.Add(new ChargebackLink { ReportId = id, WorkOrderId = l.WorkOrderId, Excluded = l.Excluded, Seq = ++i });
        for (var j = 0; j < parts.Count; j++)
            db.ChargebackParts.Add(new ChargebackPart { ReportId = id, Seq = j + 1, PartNumber = parts[j].PartNumber.Trim(), Description = ProjectEndpoints.Clean(parts[j].Description), Quantity = parts[j].Quantity, UnitCost = parts[j].UnitCost });
        for (var j = 0; j < costs.Count; j++)
            db.ChargebackCosts.Add(new ChargebackCost { ReportId = id, Seq = j + 1, Description = costs[j].Description.Trim(), Amount = Math.Round(costs[j].Amount, 2) });
        await db.SaveChangesAsync();
    }

    private static async Task<string?> CheckAsync(TorqdDb db, ChargebackSave r)
    {
        if (Validate.Required(r.Title, "Report title", 300) is { } err) return err;
        if (!ChargebackScope.All.Contains(r.Scope)) return "Pick what the report covers.";
        if (r.Scope == ChargebackScope.Project)
        {
            if (r.ProjectId is not { } p) return "Pick the project.";
            if (!await db.Projects.AnyAsync(x => x.Id == p)) return "That project doesn't exist.";
        }
        if (r.Scope == ChargebackScope.Period)
        {
            if (r.PeriodStart is null || r.PeriodEnd is null) return "Pick the period.";
            if (r.PeriodEnd <= r.PeriodStart) return "The period has to end after it starts.";
            if ((r.PeriodEnd.Value - r.PeriodStart.Value).TotalDays > 400) return "A period can be at most 400 days.";
            if (r.ProjectId is { } p && !await db.Projects.AnyAsync(x => x.Id == p)) return "That project doesn't exist.";
        }
        if (r.Scope == ChargebackScope.WorkOrder && (r.Links?.Count ?? 0) > 1) return "A single-order report links one work order. Pick \"Several work orders\" for more.";
        if (r.Scope == ChargebackScope.WorkOrder && (r.Links?.Count ?? 0) == 0 && string.IsNullOrWhiteSpace(r.WorkOrderNumber)) return "Link the work order or type its number.";
        if (r.Links is { Count: > 0 })
        {
            var ids = r.Links.Select(l => l.WorkOrderId).Distinct().ToList();
            if (await db.WorkOrders.CountAsync(w => ids.Contains(w.Id)) != ids.Count) return "One of the linked work orders doesn't exist.";
        }
        if (r.HourlyRate is < 0 or > 100_000) return "Enter an hourly rate between 0 and 100,000, or leave it blank.";
        if (r.QuantityInspected is < 0 || r.QuantityBad is < 0) return "Quantities can't be negative.";
        if (r.QuantityBad is { } b && r.QuantityInspected is { } ins && b > ins) return "Quantity bad can't be more than quantity inspected.";
        foreach (var p in r.Parts ?? [])
        {
            if (Validate.Required(p.PartNumber, "Each replaced part's number", 100) is { } e2) return e2;
            if (p.Quantity <= 0 || p.Quantity > 1_000_000) return "Each replaced part needs a quantity above 0.";
            if (p.UnitCost is < 0 or > 10_000_000) return "Unit costs have to be between 0 and 10,000,000.";
        }
        foreach (var c in r.Costs ?? [])
        {
            if (Validate.Required(c.Description, "Each cost line's description", 300) is { } e3) return e3;
            if (Math.Abs(c.Amount) > 100_000_000m) return "That amount is too large.";
        }
        string?[] shortOnes = [r.Supplier, r.SupplierReference, r.WorkOrderNumber, r.PartNumber, r.SupplierPartNumber, r.DiscoveryMethod, r.Result];
        if (shortOnes.Any(x => (x?.Length ?? 0) > 300) || (r.PartDescription?.Length ?? 0) > 1000 || (r.LotCodes?.Length ?? 0) > 1000) return "One of the fields is too long.";
        string?[] longOnes = [r.TaskDescription, r.RootCause, r.CorrectiveAction, r.Notes];
        if (longOnes.Any(x => (x?.Length ?? 0) > 8000)) return "One of the text boxes is too long.";
        return null;
    }

    private static void Apply(ChargebackReport r, ChargebackSave s)
    {
        string? C(string? x) => ProjectEndpoints.Clean(x);
        r.Title = s.Title.Trim(); r.Scope = s.Scope;
        r.ProjectId = s.Scope is ChargebackScope.Project or ChargebackScope.Period ? s.ProjectId : null;
        r.IncludeProjectTime = s.IncludeProjectTime;
        r.PeriodStart = s.Scope == ChargebackScope.Period ? s.PeriodStart?.ToUniversalTime() : null;
        r.PeriodEnd = s.Scope == ChargebackScope.Period ? s.PeriodEnd?.ToUniversalTime() : null;
        r.PeriodLabel = s.Scope == ChargebackScope.Period ? C(s.PeriodLabel) : null;
        r.FilterTypeId = s.Scope == ChargebackScope.Period ? s.FilterTypeId : null;
        r.FilterLineId = s.Scope == ChargebackScope.Period ? s.FilterLineId : null;
        r.Supplier = C(s.Supplier); r.SupplierReference = C(s.SupplierReference); r.WorkOrderNumber = C(s.WorkOrderNumber);
        r.PartNumber = C(s.PartNumber); r.PartDescription = C(s.PartDescription); r.TaskDescription = C(s.TaskDescription); r.Result = C(s.Result);
        r.QuantityInspected = s.QuantityInspected; r.QuantityBad = s.QuantityBad; r.HourlyRate = s.HourlyRate is { } h ? Math.Round(h, 2) : null;
        r.DiscoveryMethod = C(s.DiscoveryMethod); r.SupplierPartNumber = C(s.SupplierPartNumber); r.LotCodes = C(s.LotCodes);
        r.RootCause = C(s.RootCause); r.CorrectiveAction = C(s.CorrectiveAction); r.Notes = C(s.Notes);
    }

    // ---------- Read-out (screen, print and Excel use the same data) ----------

    public record OrderInfo(Guid Id, string Number, string Title, string Status, string TypeName, string? LineName, string? PartNumber, int? Quantity, bool Excluded, decimal Hours, decimal PeopleHours, decimal CrewHours, int People, string? ClosedByName, string? Findings = null, OrderFound? Found = null);

    public class Built
    {
        public required Gathered Live { get; init; }
        public required List<OrderInfo> Orders { get; init; }
        public required List<ChargebackPart> Parts { get; init; }
        public required List<ChargebackCost> Costs { get; init; }
        public required Dictionary<Guid, string> Numbers { get; init; }
        public string? ProjectName { get; init; }
        public string? TypeName { get; init; }
        public string? LineName { get; init; }
        public bool Stale { get; init; }
        public required CbEvidence Evidence { get; init; }
    }

    public static async Task<Built> BuildAsync(TorqdDb db, ChargebackReport r)
    {
        var saved = await db.ChargebackLinks.AsNoTracking().Where(l => l.ReportId == r.Id).OrderBy(l => l.Seq).Select(l => new CbLinkSave(l.WorkOrderId, l.Excluded)).ToListAsync();
        var live = await GatherAsync(db, r, saved);
        // The screen shows the linked orders as saved; new project or period orders show once the report is regenerated.
        var shown = saved;
        var ids = shown.Select(l => l.WorkOrderId).ToList();
        var wos = await db.WorkOrders.AsNoTracking().Where(w => ids.Contains(w.Id)).ToDictionaryAsync(w => w.Id);
        var types = await db.WorkOrderTypes.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name);
        var lines = await db.ProductLines.AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.Name);
        var orders = shown.Where(l => wos.ContainsKey(l.WorkOrderId)).Select(l =>
        {
            var w = wos[l.WorkOrderId];
            var rr = Rollup.Compute(live.Rollup.Counted.Where(t => t.WorkOrderId == w.Id), live.Rollup.Sessions.Where(c => c.WorkOrderId == w.Id));
            return new OrderInfo(w.Id, w.Number, w.Title, w.Status, types[w.TypeId], w.ProductLineId is { } pl && lines.TryGetValue(pl, out var ln) ? ln : null, w.PartNumber, w.Quantity, l.Excluded,
                l.Excluded ? 0 : rr.TotalHours, l.Excluded ? 0 : rr.PeopleHours, l.Excluded ? 0 : rr.CrewHours, l.Excluded ? 0 : rr.Personnel, w.ClosedByName, w.Findings,
                new OrderFound(w.DateDiscovered?.ToString("yyyy-MM-dd"), w.DiscoveredBy, w.PurchaseOrder, w.QtyAffected, w.WarrantyClaim, w.RecallNumber, w.RepairMethod) is { Any: true } f ? f : null);
        }).ToList();
        var allIds = live.Rollup.Counted.Select(t => t.WorkOrderId).Concat(live.Rollup.Sessions.Select(s => s.WorkOrderId)).Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        var numbers = await db.WorkOrders.AsNoTracking().Where(w => allIds.Contains(w.Id)).ToDictionaryAsync(w => w.Id, w => w.Number);
        var evidence = await ChargebackEvidence.LoadAsync(db, r, live.Included, numbers, live);
        return new Built
        {
            Live = live, Orders = orders, Numbers = numbers, Evidence = evidence,
            Parts = await db.ChargebackParts.AsNoTracking().Where(p => p.ReportId == r.Id).OrderBy(p => p.Seq).ToListAsync(),
            Costs = await db.ChargebackCosts.AsNoTracking().Where(c => c.ReportId == r.Id).OrderBy(c => c.Seq).ToListAsync(),
            ProjectName = r.ProjectId is { } p ? await db.Projects.Where(x => x.Id == p).Select(x => x.Name).FirstOrDefaultAsync() : null,
            TypeName = r.FilterTypeId is { } t ? types.GetValueOrDefault(t) : null,
            LineName = r.FilterLineId is { } l2 ? lines.GetValueOrDefault(l2) : null,
            Stale = r.Status == ChargebackStatus.Active && live.Fingerprint != r.TimeFingerprint,
        };
    }

    private static async Task<object> DetailAsync(TorqdDb db, ChargebackReport r)
    {
        var d = await BuildAsync(db, r);
        string On(Guid? w) => w is { } x && d.Numbers.TryGetValue(x, out var n) ? n : "Project";
        var counted = d.Live.Rollup.Counted;
        var orders = d.Orders.Where(o => !o.Excluded).ToList();
        return new
        {
            r.Id, r.Seq, r.Title, r.Scope, r.ProjectId, projectName = d.ProjectName, r.IncludeProjectTime, r.PeriodStart, r.PeriodEnd, r.PeriodLabel,
            r.FilterTypeId, r.FilterLineId, typeName = d.TypeName, lineName = d.LineName,
            r.Supplier, r.SupplierReference, r.WorkOrderNumber, r.PartNumber, r.PartDescription, r.TaskDescription, r.Result, r.QuantityInspected, r.QuantityBad,
            r.HourlyRate, r.DiscoveryMethod, r.SupplierPartNumber, r.LotCodes, r.RootCause, r.CorrectiveAction, r.Notes,
            sections = r.Sections.Split(',', StringSplitOptions.RemoveEmptyEntries),
            r.CrewHours, r.PeopleHours, r.TotalHours, r.Personnel, r.DateFrom, r.DateTo, r.LaborCost, r.PartsCost, r.OtherCost, r.Total, r.TotalledAt,
            r.Status, r.CancelledAt, r.CancelledByName, r.CancelReason, r.CreatedAt, r.CreatedByName, r.UpdatedAt, r.UpdatedByName,
            stale = d.Stale, running = d.Live.Rollup.Running,
            orders = d.Orders,
            parts = d.Parts.Select(p => new { p.PartNumber, p.Description, p.Quantity, p.UnitCost, lineCost = p.UnitCost is { } u ? Math.Round(p.Quantity * u, 2) : (decimal?)null }),
            costs = d.Costs.Select(c => new { c.Description, c.Amount }),
            workers = d.Live.Rollup.People,
            byTech = d.Live.Rollup.ByPersonAndOrder.Select(x => new { x.UserName, on = On(x.WorkOrderId), x.Hours }),
            sessions = d.Live.Rollup.Sessions.Select(s => new { on = On(s.WorkOrderId), s.StartedAt, s.EndedAt, s.PausedMinutes, s.CrewSize, s.Lead, s.Note, laborHours = Math.Round(Rollup.CrewHours(s), 2) }),
            timeLog = counted.Take(5000).Select(t => new { t.UserName, on = On(t.WorkOrderId), t.StartedAt, t.EndedAt, t.Source, hours = Math.Round((decimal)(t.EndedAt!.Value - t.StartedAt).TotalHours, 2) }),
            timeEvents = d.Evidence.TimeEvents.Take(5000).Select(e => new { e.At, who = e.Who, on = e.On, e.Event }),
            tests = new
            {
                files = d.Evidence.Tests.Select(t => new { t.FileId, t.On, t.Name, t.Batch, t.TestDate, t.Tested, t.Passed, t.Failed, t.KeyValues }),
                tested = d.Evidence.Tests.Sum(t => t.Tested ?? 0), passed = d.Evidence.Tests.Sum(t => t.Passed ?? 0), failed = d.Evidence.Tests.Sum(t => t.Failed ?? 0),
            },
            attachments = d.Evidence.Attachments.Select(f => new { f.FileId, f.On, f.Name, f.At, f.By }),
            photos = d.Evidence.Photos.Select(f => new { f.FileId, f.On, f.Name, f.At, f.By }),
            eightD = d.Evidence.EightD.Select(f => new { f.FileId, f.On, f.Name, f.At, f.By }),
            summaries = new
            {
                byType = orders.GroupBy(o => o.TypeName).Select(g => new { name = g.Key, orders = g.Count(), hours = g.Sum(o => o.Hours) }).OrderByDescending(x => x.hours),
                byLine = orders.GroupBy(o => o.LineName ?? "No product line").Select(g => new { name = g.Key, orders = g.Count(), hours = g.Sum(o => o.Hours) }).OrderByDescending(x => x.hours),
                byStatus = orders.GroupBy(o => o.Status).Select(g => new { name = g.Key, orders = g.Count() }),
            },
        };
    }

    /// <summary>The job's total quantity: the linked orders' own quantities added up. Blank when none of them has one.</summary>
    public static int? JobQuantity(Built d) { var q = d.Orders.Where(o => !o.Excluded && o.Quantity is not null).Select(o => o.Quantity!.Value).ToList(); return q.Count == 0 ? null : q.Sum(); }
    static string? BadRate(ChargebackReport r) => r.QuantityInspected is > 0 && r.QuantityBad is { } bad ? (bad * 100m / r.QuantityInspected.Value).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "%" : null;

    private static readonly Dictionary<string, string> Labels = new()
    {
        ["details"] = "Chargeback details", ["job"] = "Job", ["part"] = "Part details", ["task"] = "Task description", ["result"] = "Result and quantities",
        ["hours"] = "Total personnel and man hours", ["linked"] = "Linked work orders", ["parts"] = "Parts replaced", ["findings"] = "Findings",
        ["rootcause"] = "Supplier root cause", ["corrective"] = "Corrective action requested", ["workers"] = "Worker time summary", ["crew"] = "Crew time sessions",
        ["bytech"] = "Man hours by technician", ["notes"] = "Notes", ["summary"] = "Chargeback summary", ["signoff"] = "Sign-off and signatures",
        ["timelog"] = "Detailed time log", ["tests"] = "Test results", ["attachments"] = "Attachments", ["photos"] = "Photos and evidence", ["eightd"] = "8D Report", ["p_hours"] = "Total hours", ["p_type"] = "Hours by work order type", ["p_line"] = "Hours by product line",
        ["p_person"] = "Hours by person", ["p_counts"] = "Work order counts", ["p_detail"] = "Detail of every work order",
    };

    /// <summary>The report as an Excel workbook, with only the ticked sections, in the same order as the screen.</summary>
    public static byte[] Excel(ChargebackReport r, Built d)
    {
        var on = r.Sections.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        string On(Guid? w) => w is { } x && d.Numbers.TryGetValue(x, out var n) ? n : "Project";
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Chargeback");
        var row = 1;
        ws.Cell(row, 1).Value = $"Chargeback {r.Seq}: {r.Title}"; ws.Cell(row, 1).Style.Font.Bold = true; ws.Cell(row, 1).Style.Font.FontSize = 14; row++;
        if (r.Status == ChargebackStatus.Cancelled) { ws.Cell(row, 1).Value = $"CANCELLED: {r.CancelReason}"; row++; }
        if (d.Stale) { ws.Cell(row, 1).Value = "Time changed, regenerate"; ws.Cell(row, 1).Style.Font.FontColor = XLColor.Red; row++; }
        row++;
        void Head(string key) { ws.Cell(row, 1).Value = Labels[key]; ws.Cell(row, 1).Style.Font.Bold = true; ws.Cell(row, 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#F2E9D8"); row++; }
        void Kv(string k, object? v) { ws.Cell(row, 1).Value = k; ws.Cell(row, 2).Value = ProjectEndpoints.Cell(v); row++; }
        void Rows(string[] head, IEnumerable<object?[]> data)
        {
            for (var c = 0; c < head.Length; c++) { ws.Cell(row, c + 1).Value = head[c]; ws.Cell(row, c + 1).Style.Font.Italic = true; }
            row++;
            foreach (var x in data) { for (var c = 0; c < x.Length; c++) ws.Cell(row, c + 1).Value = ProjectEndpoints.Cell(x[c]); row++; }
        }
        var scope = r.Scope switch
        {
            ChargebackScope.Project => $"Project {d.ProjectName}",
            ChargebackScope.Period => $"Period {r.PeriodLabel}",
            ChargebackScope.WorkOrders => "Several work orders",
            _ => "One work order",
        };
        foreach (var key in CbSections.Order.Where(k => on.Contains(k) || (k == "eightd" && d.Evidence.EightD.Count > 0)))
        {
            switch (key)
            {
                case "details": Head(key); Kv("Report", $"Chargeback {r.Seq}"); Kv("Covers", scope); Kv("Supplier", r.Supplier); Kv("Supplier reference", r.SupplierReference); Kv("Created by", r.CreatedByName); Kv("Created (UTC)", r.CreatedAt); break;
                case "job": Head(key); Kv("Work order number", r.WorkOrderNumber ?? d.Orders.FirstOrDefault(o => !o.Excluded)?.Number); Kv("Job quantity", JobQuantity(d)); break;
                case "part": Head(key); Kv("Part number", r.PartNumber); Kv("Description", r.PartDescription); break;
                case "task": Head(key); Kv("Task", r.TaskDescription); break;
                case "result": Head(key); Kv("Result", r.Result); Kv("Quantity inspected", r.QuantityInspected); Kv("Quantity bad", r.QuantityBad); Kv("Quantity good", r.QuantityInspected is { } qi && r.QuantityBad is { } qb ? qi - qb : null); Kv("Bad rate", BadRate(r)); break;
                case "hours": Head(key); Kv("Total personnel", r.Personnel); Kv("Total man hours", r.TotalHours); Kv("Crew and day-worker hours", r.CrewHours); Kv("Registered people hours", r.PeopleHours); Kv("Date from (UTC)", r.DateFrom); Kv("Date to (UTC)", r.DateTo); break;
                case "linked": Head(key); Rows(["Number", "Type", "Description", "Status", "Hours", "Included"], d.Orders.Select(o => new object?[] { o.Number, o.TypeName, o.Title, o.Status, o.Hours, o.Excluded ? "Left out" : "Yes" }).Append(["Total", $"{d.Orders.Count(o => !o.Excluded)} work orders", "", "", d.Orders.Where(o => !o.Excluded).Sum(o => o.Hours), ""])); break;
                case "parts": Head(key); Rows(["Part number", "Description", "Quantity", "Unit cost", "Line cost"], d.Parts.Select(p => new object?[] { p.PartNumber, p.Description, p.Quantity, p.UnitCost, p.UnitCost is { } u ? Math.Round(p.Quantity * u, 2) : null }).Append(["Total", "", d.Parts.Sum(p => p.Quantity), null, null])); break;
                case "findings": Head(key); Kv("Discovery method", r.DiscoveryMethod); Kv("Supplier part number", r.SupplierPartNumber); Kv("Lot or date codes", r.LotCodes); foreach (var o in d.Orders.Where(o => !o.Excluded && !string.IsNullOrWhiteSpace(o.Findings))) Kv($"Found on {o.Number}", o.Findings);
                    foreach (var o in d.Orders.Where(o => !o.Excluded && o.Found is not null)) { var f = o.Found!; Kv($"{o.Number}: Date discovered", f.DateDiscovered); Kv($"{o.Number}: Discovered by", f.DiscoveredBy); Kv($"{o.Number}: PO", f.PurchaseOrder); Kv($"{o.Number}: Qty affected", f.QtyAffected); Kv($"{o.Number}: Warranty claim #", f.WarrantyClaim); Kv($"{o.Number}: Recall #", f.RecallNumber); Kv($"{o.Number}: Repair method", f.RepairMethod); }
                    break;
                case "rootcause": Head(key); Kv("Root cause", r.RootCause); break;
                case "corrective": Head(key); Kv("Corrective action", r.CorrectiveAction); break;
                case "workers": Head(key); Rows(["Person", "Entries", "Hours", "First (UTC)", "Last (UTC)"], d.Live.Rollup.People.Select(p => new object?[] { p.UserName, p.Entries, p.Hours, p.First, p.Last }).Append(["Total", d.Live.Rollup.People.Sum(p => p.Entries), d.Live.Rollup.People.Sum(p => p.Hours), null, null])); break;
                case "crew": Head(key); Rows(["On", "Started (UTC)", "Stopped (UTC)", "Paused minutes", "Crew size", "Lead", "Labor hours"], d.Live.Rollup.Sessions.Select(s => new object?[] { On(s.WorkOrderId), s.StartedAt, s.EndedAt, s.PausedMinutes, s.CrewSize, s.Lead, Math.Round(Rollup.CrewHours(s), 2) })); break;
                case "bytech": Head(key); Rows(["Technician", "On", "Hours"], d.Live.Rollup.ByPersonAndOrder.GroupBy(x => x.UserName).Select(g2 => new object?[] { g2.Key, string.Join(", ", g2.Select(x => On(x.WorkOrderId)).Distinct()), g2.Sum(x => x.Hours) })
                    .Append(["Job total", "", d.Live.Rollup.ByPersonAndOrder.Sum(x => x.Hours)])); break;
                case "notes": Head(key); Kv("Notes", r.Notes); break;
                case "summary": Head(key); Kv("Hourly rate", r.HourlyRate); Kv("Total hours", r.TotalHours); Kv("Labor cost", r.LaborCost); Kv("Parts cost", r.PartsCost); Kv("Other cost", r.OtherCost);
                    foreach (var c in d.Costs) Kv($"  {c.Description}", c.Amount);
                    Kv("Total", r.Total); break;
                case "signoff": Head(key); Kv("Prepared by", ""); Kv("Signature / date", ""); Kv("Approved by", ""); Kv("Signature / date", ""); break;
                case "timelog": Head(key); Rows(["When (UTC)", "Technician", "On", "Event"], d.Evidence.TimeEvents.Select(e => new object?[] { e.At, e.Who, e.On, e.Event })); break;
                case "tests": Head(key); Kv("Tested", d.Evidence.Tests.Sum(t => t.Tested ?? 0)); Kv("Pass", d.Evidence.Tests.Sum(t => t.Passed ?? 0)); Kv("Fail", d.Evidence.Tests.Sum(t => t.Failed ?? 0));
                    Rows(["On", "Batch / test date", "Tested", "Pass", "Fail", "Key values", "Source file"], d.Evidence.Tests.Select(t => new object?[] { t.On, string.Join(" / ", new[] { t.Batch, t.TestDate }.Where(x => x is not null)), t.Tested, t.Passed, t.Failed,
                        string.Join("; ", t.KeyValues.Select(k => $"{k.Column} {k.Min}-{k.Max} (avg {k.Average})")), t.Name })); break;
                case "attachments": Head(key); Rows(["File", "On", "Added (UTC)", "By"], d.Evidence.Attachments.Select(f => new object?[] { f.Name, f.On, f.At, f.By })); break;
                case "photos": Head(key); Rows(["Photo", "On", "Added (UTC)", "By"], d.Evidence.Photos.Select(f => new object?[] { f.Name, f.On, f.At, f.By })); break;
                case "eightd": Head(key); Rows(["8D Report", "On", "Added (UTC)", "By"], d.Evidence.EightD.Select(f => new object?[] { f.Name, f.On, f.At, f.By })); break;
                case "p_hours": Head(key); Kv("Total hours", r.TotalHours); break;
                case "p_type": Head(key); Rows(["Type", "Orders", "Hours"], d.Orders.Where(o => !o.Excluded).GroupBy(o => o.TypeName).Select(g2 => new object?[] { g2.Key, g2.Count(), g2.Sum(o => o.Hours) })); break;
                case "p_line": Head(key); Rows(["Product line", "Orders", "Hours"], d.Orders.Where(o => !o.Excluded).GroupBy(o => o.LineName ?? "No product line").Select(g2 => new object?[] { g2.Key, g2.Count(), g2.Sum(o => o.Hours) })); break;
                case "p_person": Head(key); Rows(["Person", "Hours"], d.Live.Rollup.People.Select(p => new object?[] { p.UserName, p.Hours })); break;
                case "p_counts": Head(key); Rows(["Status", "Orders"], d.Orders.Where(o => !o.Excluded).GroupBy(o => o.Status).Select(g2 => new object?[] { g2.Key, g2.Count() })); break;
                case "p_detail": Head(key); Rows(["Number", "Type", "Line", "Part", "Quantity", "People", "Registered hours", "Crew hours", "Total hours", "Closed by"], d.Orders.Where(o => !o.Excluded).Select(o => new object?[] { o.Number, o.TypeName, o.LineName, o.PartNumber, o.Quantity, o.People, o.PeopleHours, o.CrewHours, o.Hours, o.ClosedByName })); break;
            }
            row++;
        }
        ws.Column(1).Width = 30; ws.Column(2).Width = 40;
        for (var c = 3; c <= 10; c++) ws.Column(c).Width = 16;
        var ms = new MemoryStream(); wb.SaveAs(ms);
        return ms.ToArray();
    }
}
