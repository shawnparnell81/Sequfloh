using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;
using Torqd.Api.Work;

namespace Torqd.Api.Projects;

public record ProjectSave(string Name, string? Reference, string? Customer, string? Description, string? Notes);
public record ProjectCostLine(string Description, decimal Amount, string? Note);
public record LinkOrders(List<Guid> WorkOrderIds);
public record ProjectReason(string? Reason);
public record ProjectClock(string? Activity);
public record CrewSessionSave(Guid? WorkOrderId, Guid? ProjectId, DateTime StartedAt, DateTime EndedAt, int PausedMinutes, int CrewSize, string? Lead, string? Note);

/// <summary>Projects: their work orders, time on the project and its orders, crew sessions and typed cost lines.</summary>
public static class ProjectEndpoints
{
    public static void MapProjects(this WebApplication app)
    {
        var g = app.MapGroup("/api/projects");

        g.MapGet("", async (string? status, string? q, TorqdDb db) =>
        {
            var p = db.Projects.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(status)) p = p.Where(x => x.Status == status);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{SystemEndpoints.EscapeLike(q.Trim())}%";
                p = p.Where(x => EF.Functions.ILike(x.Name, like, "\\") || EF.Functions.ILike(x.Reference ?? "", like, "\\") || EF.Functions.ILike(x.Customer ?? "", like, "\\"));
            }
            var list = await p.OrderByDescending(x => x.CreatedAt).Take(1000).ToListAsync();
            var ids = list.Select(x => x.Id).ToList();
            var wos = await db.WorkOrders.AsNoTracking().Where(w => w.ProjectId != null && ids.Contains(w.ProjectId.Value)).Select(w => new { w.Id, ProjectId = w.ProjectId!.Value, w.Status }).ToListAsync();
            var data = await LoadAsync(db, ids);
            var costs = (await db.ProjectCosts.AsNoTracking().Where(c => ids.Contains(c.ProjectId)).ToListAsync()).ToLookup(c => c.ProjectId);
            return Results.Ok(list.Select(x =>
            {
                var r = Rollup.Compute(data.Time.Where(t => data.ProjectOf(t.WorkOrderId, t.ProjectId) == x.Id), data.Crew.Where(c => data.ProjectOf(c.WorkOrderId, c.ProjectId) == x.Id));
                var mine = wos.Where(w => w.ProjectId == x.Id).ToList();
                return new
                {
                    x.Id, x.Name, x.Reference, x.Customer, x.Status, x.CreatedAt, x.CreatedByName,
                    orders = mine.Count, openOrders = mine.Count(w => WoStatus.Open.Contains(w.Status)),
                    r.TotalHours, r.PeopleHours, r.CrewHours, running = r.Running, costTotal = costs[x.Id].Sum(c => c.Amount),
                };
            }));
        }).RequireAny(Permissions.ProjectsView);

        // Small list for dropdowns (new work order, clock on a project, chargeback filters).
        g.MapGet("/pick", async (bool? open, TorqdDb db) =>
        {
            var p = db.Projects.AsNoTracking().AsQueryable();
            if (open == true) p = p.Where(x => x.Status == ProjectStatus.Open);
            return Results.Ok(await p.OrderBy(x => x.NameKey).Select(x => new { x.Id, x.Name, x.Reference, x.Status }).ToListAsync());
        }).RequireAny(Permissions.ProjectsView, Permissions.WoCreate, Permissions.TimeLog, Permissions.TimeManage, Permissions.ChargebacksEdit);

        // Orders that can be added to a project (not in another project).
        g.MapGet("/wo-lookup", async (string? q, TorqdDb db) =>
        {
            var w = db.WorkOrders.AsNoTracking().Where(x => x.ProjectId == null);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{SystemEndpoints.EscapeLike(q.Trim())}%";
                w = w.Where(x => EF.Functions.ILike(x.Number, like, "\\") || EF.Functions.ILike(x.Title, like, "\\") || EF.Functions.ILike(x.PartNumber ?? "", like, "\\"));
            }
            return Results.Ok(await w.OrderByDescending(x => x.CreatedAt).Take(30).Select(x => new { x.Id, x.Number, x.Title, x.Status, x.PartNumber }).ToListAsync());
        }).RequireAny(Permissions.ProjectsEdit);

        g.MapGet("/{id:guid}", async (Guid id, TorqdDb db, CurrentUser current) =>
        {
            var p = await db.Projects.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            return p is null ? Results.NotFound() : Results.Ok(await DetailAsync(db, p, current));
        }).RequireAny(Permissions.ProjectsView);

        g.MapPost("", async (ProjectSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            if (await CheckAsync(db, req, null) is { } err) return Validate.Problem(err);
            var me = (await current.GetAsync())!;
            var p = new Project { CreatedById = me.Id, CreatedByName = me.DisplayName, UpdatedByName = me.DisplayName };
            Apply(p, req);
            db.Projects.Add(p);
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "project", p.Id.ToString(), $"Created project {p.Name}");
            return Results.Created($"/api/projects/{p.Id}", new { id = p.Id });
        }).RequireAny(Permissions.ProjectsEdit);

        g.MapPut("/{id:guid}", async (Guid id, ProjectSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var p = await db.Projects.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (p.Status == ProjectStatus.Cancelled) return Validate.Problem("Reopen the project before editing it.", 409);
            if (await CheckAsync(db, req, id) is { } err) return Validate.Problem(err);
            Apply(p, req);
            p.UpdatedAt = DateTime.UtcNow; p.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "project", id.ToString(), $"Edited project {p.Name}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.ProjectsEdit);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var p = await db.Projects.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (await db.WorkOrders.AnyAsync(w => w.ProjectId == id)) return Validate.Problem("This project has work orders, so it can't be deleted. Close or cancel it instead.", 409);
            if (await db.TimeEntries.AnyAsync(t => t.ProjectId == id) || await db.CrewSessions.AnyAsync(c => c.ProjectId == id))
                return Validate.Problem("This project has time logged, so it can't be deleted. Close or cancel it instead; the time stays counted.", 409);
            if (await db.Chargebacks.AnyAsync(c => c.ProjectId == id)) return Validate.Problem("A chargeback report uses this project, so it can't be deleted.", 409);
            db.Projects.Remove(p);
            await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "project", id.ToString(), $"Deleted project {p.Name}");
            return Results.NoContent();
        }).RequireAny(Permissions.ProjectsDelete);

        g.MapPost("/{id:guid}/close", (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) => Status(db, current, audit, id, null, "close"))
            .RequireAny(Permissions.ProjectsEdit);
        g.MapPost("/{id:guid}/cancel", (Guid id, ProjectReason req, TorqdDb db, CurrentUser current, AuditTrail audit) => Status(db, current, audit, id, req.Reason, "cancel"))
            .RequireAny(Permissions.ProjectsEdit);
        g.MapPost("/{id:guid}/reopen", (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) => Status(db, current, audit, id, null, "reopen"))
            .RequireAny(Permissions.ProjectsEdit);

        g.MapPost("/{id:guid}/work-orders", async (Guid id, LinkOrders req, TorqdDb db, AuditTrail audit) =>
        {
            var p = await db.Projects.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (p.Status != ProjectStatus.Open) return Validate.Problem("Reopen the project before adding work orders.", 409);
            var list = await db.WorkOrders.Where(w => req.WorkOrderIds.Contains(w.Id)).ToListAsync();
            if (list.Count != req.WorkOrderIds.Distinct().Count()) return Validate.Problem("One of those work orders doesn't exist.");
            var taken = list.FirstOrDefault(w => w.ProjectId != null && w.ProjectId != id);
            if (taken is not null)
            {
                var other = await db.Projects.Where(x => x.Id == taken.ProjectId).Select(x => x.Name).FirstOrDefaultAsync();
                return Validate.Problem($"{taken.Number} is already in project {other}. Remove it there first.", 409);
            }
            foreach (var w in list) w.ProjectId = id;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "project", id.ToString(), $"Added {string.Join(", ", list.Select(w => w.Number))} to project {p.Name}");
            return Results.Ok(new { added = list.Count });
        }).RequireAny(Permissions.ProjectsEdit);

        g.MapDelete("/{id:guid}/work-orders/{woId:guid}", async (Guid id, Guid woId, TorqdDb db, AuditTrail audit) =>
        {
            var w = await db.WorkOrders.FirstOrDefaultAsync(x => x.Id == woId && x.ProjectId == id);
            if (w is null) return Results.NotFound();
            w.ProjectId = null;
            await db.ChargebackLinks.Where(l => l.WorkOrderId == woId && db.Chargebacks.Any(c => c.Id == l.ReportId && c.Scope == ChargebackScope.Project && c.ProjectId == id)).ExecuteDeleteAsync();
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "project", id.ToString(), $"Removed {w.Number} from the project");
            return Results.NoContent();
        }).RequireAny(Permissions.ProjectsEdit);

        g.MapPut("/{id:guid}/costs", async (Guid id, List<ProjectCostLine> lines, TorqdDb db, AuditTrail audit) =>
        {
            var p = await db.Projects.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (p.Status == ProjectStatus.Cancelled) return Validate.Problem("Reopen the project before changing its costs.", 409);
            foreach (var l in lines)
            {
                if (Validate.Required(l.Description, "Each cost line's description", 300) is { } err) return Validate.Problem(err);
                if (Math.Abs(l.Amount) > 100_000_000m) return Validate.Problem("That amount is too large.");
                if ((l.Note?.Length ?? 0) > 1000) return Validate.Problem("A note is too long.");
            }
            await db.ProjectCosts.Where(c => c.ProjectId == id).ExecuteDeleteAsync();
            for (var i = 0; i < lines.Count; i++)
                db.ProjectCosts.Add(new ProjectCost { ProjectId = id, Seq = i + 1, Description = lines[i].Description.Trim(), Amount = Math.Round(lines[i].Amount, 2), Note = Clean(lines[i].Note) });
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "project", id.ToString(), $"Changed the cost lines on project {p.Name}");
            return Results.Ok(new { count = lines.Count });
        }).RequireAny(Permissions.ProjectsEdit);

        // Clock on the project itself (work that isn't on one of its orders).
        g.MapPost("/{id:guid}/clock", async (Guid id, ProjectClock req, TorqdDb db, CurrentUser current) =>
        {
            var p = await db.Projects.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (p.Status != ProjectStatus.Open) return Validate.Problem("This project isn't open.", 409);
            if ((req.Activity?.Length ?? 0) > 200) return Validate.Problem("That's too long.");
            var me = (await current.GetAsync())!;
            var t = await WorkClock.StartAsync(db, me, null, Clean(req.Activity), id);
            return Results.Ok(new { t.Id });
        }).RequireAny(Permissions.TimeLog);

        g.MapGet("/{id:guid}/export", async (Guid id, TorqdDb db) =>
        {
            var p = await db.Projects.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            var data = await LoadAsync(db, [id]);
            var r = Rollup.Compute(data.Time, data.Crew);
            var wos = await db.WorkOrders.AsNoTracking().Where(w => w.ProjectId == id).OrderBy(w => w.CreatedAt).ToListAsync();
            var types = await db.WorkOrderTypes.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name);
            var costs = await db.ProjectCosts.AsNoTracking().Where(c => c.ProjectId == id).OrderBy(c => c.Seq).ToListAsync();
            using var wb = new XLWorkbook();
            var ws = wb.AddWorksheet("Project");
            var row = 1;
            void Kv(string k, object? v) { ws.Cell(row, 1).Value = k; ws.Cell(row, 1).Style.Font.Bold = true; ws.Cell(row, 2).Value = Cell(v); row++; }
            Kv("Project", p.Name); Kv("Reference", p.Reference); Kv("Customer", p.Customer); Kv("Status", p.Status); Kv("Description", p.Description);
            Kv("Work orders", wos.Count); Kv("Registered people hours", r.PeopleHours); Kv("Crew and day-worker hours", r.CrewHours); Kv("Total hours", r.TotalHours);
            Kv("Cost lines total", costs.Sum(c => c.Amount)); Kv("Created", p.CreatedAt); Kv("Created by", p.CreatedByName);
            ws.Columns().AdjustToContents();
            var wsW = wb.AddWorksheet("Work orders");
            Table(wsW, ["Number", "Type", "Description", "Status", "Part number", "Hours"], wos.Select(w => new object?[] { w.Number, types[w.TypeId], w.Title, w.Status, w.PartNumber,
                Rollup.Compute(data.Time.Where(t => t.WorkOrderId == w.Id), data.Crew.Where(c => c.WorkOrderId == w.Id)).TotalHours }));
            var number = wos.ToDictionary(w => w.Id, w => w.Number);
            Table(wb.AddWorksheet("Time"), ["Person", "On", "Started (UTC)", "Ended (UTC)", "Hours"], r.Counted.Select(t => new object?[] { t.UserName,
                t.WorkOrderId is { } wid && number.TryGetValue(wid, out var n) ? n : "Project", t.StartedAt, t.EndedAt, Math.Round((decimal)(t.EndedAt!.Value - t.StartedAt).TotalHours, 2) }));
            Table(wb.AddWorksheet("Crew sessions"), ["On", "Started (UTC)", "Ended (UTC)", "Paused minutes", "Crew size", "Lead", "Labor hours", "Note"], r.Sessions.Select(c => new object?[] {
                c.WorkOrderId is { } wid && number.TryGetValue(wid, out var n) ? n : "Project", c.StartedAt, c.EndedAt, c.PausedMinutes, c.CrewSize, c.Lead, Math.Round(Rollup.CrewHours(c), 2), c.Note }));
            Table(wb.AddWorksheet("Costs"), ["Description", "Amount", "Note"], costs.Select(c => new object?[] { c.Description, c.Amount, c.Note }));
            var ms = new MemoryStream(); wb.SaveAs(ms);
            return Results.File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{SafeName(p.Name)}.xlsx");
        }).RequireAny(Permissions.ProjectsView);

        // ---------- Crew and day-worker time ----------
        var cs = app.MapGroup("/api/crew-sessions");
        cs.MapPost("", async (CrewSessionSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            if ((req.WorkOrderId is null) == (req.ProjectId is null)) return Validate.Problem("Put the session on a work order or a project.");
            var s = req.StartedAt.ToUniversalTime(); var e = req.EndedAt.ToUniversalTime();
            if (e <= s) return Validate.Problem("The stop has to be after the start.");
            if (e > DateTime.UtcNow.AddMinutes(5)) return Validate.Problem("Time can't end in the future.");
            if ((e - s).TotalHours > 24) return Validate.Problem("One session can't be longer than 24 hours.");
            if (req.PausedMinutes < 0 || req.PausedMinutes >= (e - s).TotalMinutes) return Validate.Problem("Paused time has to be less than the session.");
            if (req.CrewSize is < 1 or > 500) return Validate.Problem("Crew size has to be between 1 and 500.");
            if ((req.Lead?.Length ?? 0) > 200 || (req.Note?.Length ?? 0) > 1000) return Validate.Problem("That's too long.");
            if (req.WorkOrderId is { } w)
            {
                if (!await current.HasAsync(Permissions.WoWork) && !await current.HasAsync(Permissions.WoEdit) && !await current.HasAsync(Permissions.TimeManage))
                    return Validate.Problem("You don't have permission. An Admin can grant it.", 403);
                if (!await db.WorkOrders.AnyAsync(x => x.Id == w)) return Validate.Problem("That work order doesn't exist.");
            }
            if (req.ProjectId is { } pid)
            {
                if (!await current.HasAsync(Permissions.ProjectsEdit) && !await current.HasAsync(Permissions.TimeManage))
                    return Validate.Problem("You don't have permission. An Admin can grant it.", 403);
                if (!await db.Projects.AnyAsync(x => x.Id == pid)) return Validate.Problem("That project doesn't exist.");
            }
            var me = (await current.GetAsync())!;
            var c = new CrewSession { WorkOrderId = req.WorkOrderId, ProjectId = req.ProjectId, StartedAt = s, EndedAt = e, PausedMinutes = req.PausedMinutes, CrewSize = req.CrewSize, Lead = Clean(req.Lead), Note = Clean(req.Note), CreatedById = me.Id, CreatedByName = me.DisplayName };
            db.CrewSessions.Add(c);
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "time", c.Id.ToString(), $"Added a crew session of {c.CrewSize}");
            return Results.Created($"/api/crew-sessions/{c.Id}", new { id = c.Id });
        }).RequireAny(Permissions.WoWork, Permissions.WoEdit, Permissions.ProjectsEdit, Permissions.TimeManage);

        cs.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var c = await db.CrewSessions.FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            var me = (await current.GetAsync())!;
            if (c.CreatedById != me.Id && !await current.HasAsync(Permissions.TimeManage)) return Validate.Problem("Only the person who added it, or someone who manages time, can delete it.", 403);
            db.CrewSessions.Remove(c);
            await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "time", id.ToString(), "Deleted a crew session");
            return Results.NoContent();
        }).RequireAny(Permissions.WoWork, Permissions.WoEdit, Permissions.ProjectsEdit, Permissions.TimeManage);

        cs.MapGet("", async (Guid? workOrderId, Guid? projectId, TorqdDb db) =>
        {
            var q = db.CrewSessions.AsNoTracking().AsQueryable();
            if (workOrderId is { } w) q = q.Where(c => c.WorkOrderId == w);
            else if (projectId is { } p) q = q.Where(c => c.ProjectId == p);
            else return Validate.Problem("Pick a work order or project.");
            var list = await q.OrderByDescending(c => c.StartedAt).ToListAsync();
            return Results.Ok(list.Select(c => new { c.Id, c.WorkOrderId, c.ProjectId, c.StartedAt, c.EndedAt, c.PausedMinutes, c.CrewSize, c.Lead, c.Note, c.CreatedById, c.CreatedByName,
                laborHours = Math.Round(Rollup.CrewHours(new CrewRow(c.Id, c.WorkOrderId, c.ProjectId, c.StartedAt, c.EndedAt, c.PausedMinutes, c.CrewSize, c.Lead, c.Note)), 2) }));
        }).RequireAny(Permissions.WoView, Permissions.ProjectsView);
    }

    /// <summary>Time and crew sessions for projects: on the project itself and on every order in it.</summary>
    public record ProjectData(List<TimeRow> Time, List<CrewRow> Crew, Dictionary<Guid, Guid> OrderProject)
    {
        public Guid? ProjectOf(Guid? workOrderId, Guid? projectId) => workOrderId is { } w ? (OrderProject.TryGetValue(w, out var p) ? p : null) : projectId;
    }

    public static async Task<ProjectData> LoadAsync(TorqdDb db, List<Guid> projectIds)
    {
        var orders = await db.WorkOrders.AsNoTracking().Where(w => w.ProjectId != null && projectIds.Contains(w.ProjectId.Value)).Select(w => new { w.Id, P = w.ProjectId!.Value }).ToListAsync();
        var oids = orders.Select(o => o.Id).ToList();
        var time = await db.TimeEntries.AsNoTracking()
            .Where(t => (t.ProjectId != null && projectIds.Contains(t.ProjectId.Value)) || (t.WorkOrderId != null && oids.Contains(t.WorkOrderId.Value)))
            .Select(t => new TimeRow(t.Id, t.UserId, t.UserName, t.WorkOrderId, t.ProjectId, t.StartedAt, t.EndedAt, t.UpdatedAt, t.Source)).ToListAsync();
        var crew = await db.CrewSessions.AsNoTracking()
            .Where(c => (c.ProjectId != null && projectIds.Contains(c.ProjectId.Value)) || (c.WorkOrderId != null && oids.Contains(c.WorkOrderId.Value)))
            .Select(c => new CrewRow(c.Id, c.WorkOrderId, c.ProjectId, c.StartedAt, c.EndedAt, c.PausedMinutes, c.CrewSize, c.Lead, c.Note)).ToListAsync();
        return new ProjectData(time, crew, orders.ToDictionary(o => o.Id, o => o.P));
    }

    private static async Task<object> DetailAsync(TorqdDb db, Project p, CurrentUser current)
    {
        var data = await LoadAsync(db, [p.Id]);
        var r = Rollup.Compute(data.Time, data.Crew);
        var wos = await db.WorkOrders.AsNoTracking().Where(w => w.ProjectId == p.Id).OrderByDescending(w => w.CreatedAt).ToListAsync();
        var cards = await WorkOrderEndpoints.Cards(db, wos);
        var orderHours = wos.ToDictionary(w => w.Id, w => Rollup.Compute(data.Time.Where(t => t.WorkOrderId == w.Id), data.Crew.Where(c => c.WorkOrderId == w.Id)).TotalHours);
        var projectOnly = Rollup.Compute(data.Time.Where(t => t.WorkOrderId == null), data.Crew.Where(c => c.WorkOrderId == null));
        var access = await TimeAccess.ForAsync(db, current);
        var timeQ = db.TimeEntries.AsNoTracking().Where(t => t.ProjectId == p.Id);
        timeQ = access.Entries(timeQ, null);
        var time = await timeQ.OrderByDescending(t => t.StartedAt)
            .Select(t => new { t.Id, t.UserId, t.UserName, t.Activity, t.StartedAt, t.EndedAt, t.Note, t.Source }).ToListAsync();
        var costs = await db.ProjectCosts.AsNoTracking().Where(c => c.ProjectId == p.Id).OrderBy(c => c.Seq).Select(c => new { c.Id, c.Description, c.Amount, c.Note }).ToListAsync();
        var woIds = wos.Select(w => w.Id).ToList();
        var reports = await db.Chargebacks.AsNoTracking().Where(c => c.ProjectId == p.Id || db.ChargebackLinks.Any(l => l.ReportId == c.Id && woIds.Contains(l.WorkOrderId)))
            .OrderByDescending(c => c.CreatedAt).Select(c => new { c.Id, c.Seq, c.Title, c.Status, c.Total, c.TotalHours, c.CreatedAt }).ToListAsync();
        return new
        {
            p.Id, p.Name, p.Reference, p.Customer, p.Description, p.Notes, p.Status, p.ClosedAt, p.ClosedByName, p.CancelledAt, p.CancelledByName, p.CancelReason,
            p.CreatedAt, p.CreatedByName, p.UpdatedAt, p.UpdatedByName,
            totals = new { r.TotalHours, r.PeopleHours, r.CrewHours, r.Personnel, r.DateFrom, r.DateTo, r.Running, projectHours = projectOnly.TotalHours, costTotal = costs.Sum(c => c.Amount) },
            people = access.All ? r.People : r.People.Where(x => access.CanSee(x.UserId)).ToList(),
            orders = cards, orderHours, time, costs, reports,
        };
    }

    private static async Task<IResult> Status(TorqdDb db, CurrentUser current, AuditTrail audit, Guid id, string? reason, string action)
    {
        var p = await db.Projects.FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return Results.NotFound();
        var me = (await current.GetAsync())!;
        switch (action)
        {
            case "close":
                if (p.Status != ProjectStatus.Open) return Validate.Problem("Only an open project can be closed.", 409);
                p.Status = ProjectStatus.Closed; p.ClosedAt = DateTime.UtcNow; p.ClosedByName = me.DisplayName;
                await db.TimeEntries.Where(t => t.ProjectId == id && t.EndedAt == null).ExecuteUpdateAsync(u => u.SetProperty(t => t.EndedAt, DateTime.UtcNow).SetProperty(t => t.UpdatedAt, DateTime.UtcNow));
                break;
            case "cancel":
                if (p.Status == ProjectStatus.Cancelled) return Validate.Problem("This project is already cancelled.", 409);
                if (Validate.Required(reason, "Reason", 500) is { } err) return Validate.Problem(err);
                p.Status = ProjectStatus.Cancelled; p.CancelledAt = DateTime.UtcNow; p.CancelledByName = me.DisplayName; p.CancelReason = reason!.Trim();
                await db.TimeEntries.Where(t => t.ProjectId == id && t.EndedAt == null).ExecuteUpdateAsync(u => u.SetProperty(t => t.EndedAt, DateTime.UtcNow).SetProperty(t => t.UpdatedAt, DateTime.UtcNow));
                break;
            default:
                if (p.Status == ProjectStatus.Open) return Validate.Problem("This project is already open.", 409);
                p.Status = ProjectStatus.Open; p.ClosedAt = null; p.ClosedByName = null; p.CancelledAt = null; p.CancelledByName = null; p.CancelReason = null;
                break;
        }
        p.UpdatedAt = DateTime.UtcNow; p.UpdatedByName = me.DisplayName;
        await db.SaveChangesAsync();
        await audit.RecordAsync(action, "project", id.ToString(), $"{action switch { "close" => "Closed", "cancel" => "Cancelled", _ => "Reopened" }} project {p.Name}");
        return Results.Ok(new { id, p.Status });
    }

    private static async Task<string?> CheckAsync(TorqdDb db, ProjectSave r, Guid? id)
    {
        if (Validate.Required(r.Name, "Project name", 200) is { } err) return err;
        if ((r.Reference?.Length ?? 0) > 100 || (r.Customer?.Length ?? 0) > 200 || (r.Description?.Length ?? 0) > 2000 || (r.Notes?.Length ?? 0) > 4000) return "That's too long.";
        var key = r.Name.Trim().ToUpperInvariant();
        if (await db.Projects.AnyAsync(p => p.NameKey == key && p.Id != id)) return "A project with that name already exists.";
        return null;
    }

    private static void Apply(Project p, ProjectSave r)
    {
        p.Name = r.Name.Trim(); p.NameKey = p.Name.ToUpperInvariant();
        p.Reference = Clean(r.Reference); p.Customer = Clean(r.Customer); p.Description = Clean(r.Description); p.Notes = Clean(r.Notes);
    }

    public static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public static XLCellValue Cell(object? v) => v switch
    {
        null => Blank.Value, DateTime d => d, decimal m => m, double d => d, int i => i, bool b => b ? "Yes" : "No", var o => o.ToString() ?? "",
    };

    public static void Table(IXLWorksheet ws, string[] head, IEnumerable<object?[]> rows, int startRow = 1)
    {
        for (var c = 0; c < head.Length; c++) { ws.Cell(startRow, c + 1).Value = head[c]; ws.Cell(startRow, c + 1).Style.Font.Bold = true; }
        var r = startRow + 1;
        foreach (var row in rows) { for (var c = 0; c < row.Length; c++) ws.Cell(r, c + 1).Value = Cell(row[c]); r++; }
        Services.DateFormats.Apply(ws);
        ws.Columns().AdjustToContents();
    }

    /// <summary>Only for the download's suggested name; the project's own name is never changed.</summary>
    public static string SafeName(string s) => string.Concat(s.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) || ch is '"' or '/' or '\\' ? '_' : ch)).Trim();
}
