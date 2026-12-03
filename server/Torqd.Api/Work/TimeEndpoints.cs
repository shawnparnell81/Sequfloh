using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;

namespace Torqd.Api.Work;

public record ClockStart(string? Activity, Guid? ProjectId = null);
public record TimeSave(Guid? WorkOrderId, string? Activity, DateTime StartedAt, DateTime EndedAt, string? Note, Guid? UserId, Guid? ProjectId = null);
public record CorrectionSave(DateTime StartedAt, DateTime EndedAt, string Reason);
public record Decision(string? Note);
public record PauseStart(string Reason);

/// <summary>Clocks, timesheets, past time and correction requests.</summary>
public static class TimeEndpoints
{
    public static void MapTime(this WebApplication app)
    {
        var g = app.MapGroup("/api/time");

        g.MapGet("/running", async (TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            var t = await db.TimeEntries.AsNoTracking().Where(x => x.UserId == me.Id && x.EndedAt == null)
                .Select(x => new { x.Id, x.WorkOrderId, x.ProjectId, x.Activity, x.StartedAt, x.Source, x.ResumeWorkOrderId,
                    resumeWorkOrderNumber = db.WorkOrders.Where(w => w.Id == x.ResumeWorkOrderId).Select(w => w.Number).FirstOrDefault(), workOrderNumber = db.WorkOrders.Where(w => w.Id == x.WorkOrderId).Select(w => w.Number).FirstOrDefault(), projectName = db.Projects.Where(p => p.Id == x.ProjectId).Select(p => p.Name).FirstOrDefault() })
                .FirstOrDefaultAsync();
            return Results.Ok(new { running = t, serverNow = DateTime.UtcNow });
        }).RequireAny();

        // People whose time the signed-in person can manage (everyone, or the roles listed on their role).
        g.MapGet("/people", async (TorqdDb db, CurrentUser current) =>
        {
            var access = await TimeAccess.ForAsync(db, current);
            var q = db.Users.AsNoTracking().Where(u => u.IsActive);
            if (!access.All) q = q.Where(u => access.ManagedUserIds.Contains(u.Id));
            return Results.Ok(await q.OrderBy(u => u.DisplayName).Select(u => new { u.Id, u.DisplayName }).ToListAsync());
        }).RequireAny();

        // General work or a project (not on an order). Order clocks start from the order itself.
        g.MapPost("/clock/start", async (ClockStart req, TorqdDb db, CurrentUser current) =>
        {
            if (req.ProjectId is { } pid)
            {
                var p = await db.Projects.AsNoTracking().FirstOrDefaultAsync(x => x.Id == pid);
                if (p is null) return Validate.Problem("That project doesn't exist.");
                if (p.Status != ProjectStatus.Open) return Validate.Problem("That project isn't open.", 409);
                if ((req.Activity?.Length ?? 0) > 200) return Validate.Problem("That's too long.");
            }
            else if (Validate.Required(req.Activity, "What you're working on", 200) is { } err) return Validate.Problem(err);
            var me = (await current.GetAsync())!;
            var t = await WorkClock.StartAsync(db, me, null, Clean(req.Activity), req.ProjectId);
            return Results.Ok(new { t.Id });
        }).RequireAny();

        g.MapPost("/clock/stop", async (TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            return Results.Ok(new { stopped = await WorkClock.StopMineAsync(db, me.Id) });
        }).RequireAny();

        // Pause job (Break) or (Lunch): the job clock stops and a pause runs, which is never job time. Resume goes back to the same job.
        g.MapPost("/pause", async (PauseStart req, TorqdDb db, CurrentUser current) =>
        {
            if (req.Reason is not ("Break" or "Lunch")) return Validate.Problem("Pick Break or Lunch.");
            var me = (await current.GetAsync())!;
            var running = await db.TimeEntries.FirstOrDefaultAsync(t => t.UserId == me.Id && t.EndedAt == null);
            if (running?.WorkOrderId is not { } wo) return Validate.Problem("You're not clocked on a job.", 409);
            var now = DateTime.UtcNow;
            running.EndedAt = now; running.UpdatedAt = now;
            db.TimeEntries.Add(new TimeEntry { UserId = me.Id, UserName = me.DisplayName, Activity = req.Reason, StartedAt = now, Source = "pause", ResumeWorkOrderId = wo });
            await db.SaveChangesAsync();
            return Results.Ok();
        }).RequireAny();

        g.MapPost("/resume", async (TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            var p = await db.TimeEntries.FirstOrDefaultAsync(t => t.UserId == me.Id && t.EndedAt == null && t.Source == "pause");
            if (p is null) return Validate.Problem("You're not on a pause.", 409);
            var now = DateTime.UtcNow;
            p.EndedAt = now; p.UpdatedAt = now;
            await db.SaveChangesAsync();
            if (p.ResumeWorkOrderId is { } wo && await db.WorkOrders.AnyAsync(w => w.Id == wo && (w.Status == WoStatus.New || w.Status == WoStatus.InWork)))
                await WorkClock.StartAsync(db, me, wo, null);
            return Results.Ok();
        }).RequireAny();

        g.MapGet("/entries", async (DateTime? from, DateTime? to, Guid? userId, Guid? workOrderId, TorqdDb db, CurrentUser current) =>
        {
            var access = await TimeAccess.ForAsync(db, current);
            if (userId is { } uid && !access.CanSee(uid)) return Validate.Problem("You can only see your own time.", 403);
            var q = access.Entries(db.TimeEntries.AsNoTracking(), userId);
            if (from is { } f) q = q.Where(t => (t.EndedAt ?? DateTime.UtcNow) >= f.ToUniversalTime());
            if (to is { } tt) q = q.Where(t => t.StartedAt < tt.ToUniversalTime());
            if (workOrderId is { } w) q = q.Where(t => t.WorkOrderId == w);
            var list = await q.OrderByDescending(t => t.StartedAt).Take(5000)
                .Select(t => new
                {
                    t.Id, t.UserId, t.UserName, t.WorkOrderId, t.ProjectId, t.Activity, t.StartedAt, t.EndedAt, t.Note, t.Source, t.UpdatedByName,
                    projectName = db.Projects.Where(p => p.Id == t.ProjectId).Select(p => p.Name).FirstOrDefault(),
                    workOrderNumber = db.WorkOrders.Where(x => x.Id == t.WorkOrderId).Select(x => x.Number).FirstOrDefault(),
                    workOrderTitle = db.WorkOrders.Where(x => x.Id == t.WorkOrderId).Select(x => x.Title).FirstOrDefault(),
                    pendingCorrection = db.TimeCorrections.Any(c => c.TimeEntryId == t.Id && c.Status == CorrectionStatus.Pending),
                }).ToListAsync();
            return Results.Ok(list);
        }).RequireAny();

        g.MapGet("/export", async (DateTime? from, DateTime? to, Guid? userId, TorqdDb db, CurrentUser current) =>
        {
            var access = await TimeAccess.ForAsync(db, current);
            if (userId is { } uid && !access.CanSee(uid)) return Validate.Problem("You can only export your own time.", 403);
            var q = access.Entries(db.TimeEntries.AsNoTracking(), userId);
            if (from is { } f) q = q.Where(t => (t.EndedAt ?? DateTime.UtcNow) >= f.ToUniversalTime());
            if (to is { } tt) q = q.Where(t => t.StartedAt < tt.ToUniversalTime());
            var rows = await q.OrderBy(t => t.StartedAt).Select(t => new { t, number = db.WorkOrders.Where(x => x.Id == t.WorkOrderId).Select(x => x.Number).FirstOrDefault(), project = db.Projects.Where(p => p.Id == t.ProjectId).Select(p => p.Name).FirstOrDefault() }).ToListAsync();
            var sb = new StringBuilder("Person,Work order,Project,Activity,Started (UTC),Ended (UTC),Hours,Source,Note\r\n");
            var now = DateTime.UtcNow;
            foreach (var r in rows)
                sb.Append(string.Join(",", Csv(r.t.UserName), Csv(r.number), Csv(r.project), Csv(r.t.Activity), Csv(Services.DateFormats.DateTime(r.t.StartedAt)),
                    Csv(r.t.EndedAt is { } e ? Services.DateFormats.DateTime(e) : "running"), (WorkClock.Minutes(r.t, now) / 60).ToString("0.00", CultureInfo.InvariantCulture),
                    Csv(r.t.Source), Csv(r.t.Note))).Append("\r\n");
            return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv", "time.csv");
        }).RequireAny();

        // Past time: for yourself with Track my time; for someone else with Manage everyone's time.
        g.MapPost("/entries", async (TimeSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var me = (await current.GetAsync())!;
            var access = await TimeAccess.ForAsync(db, current);
            var userId = req.UserId ?? me.Id;
            if (userId != me.Id && !access.CanManage(userId)) return Validate.Problem("You can only add your own time.", 403);
            if (userId == me.Id && !access.All && !await current.HasAsync(Permissions.TimeLog)) return Validate.Problem("You can't add time.", 403);
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
            if (user is null) return Validate.Problem("That person doesn't exist.");
            if (await CheckAsync(db, req, userId, null) is { } err) return Validate.Problem(err);
            var t = new TimeEntry
            {
                UserId = userId, UserName = user.DisplayName, WorkOrderId = req.WorkOrderId, ProjectId = req.WorkOrderId is null ? req.ProjectId : null, Activity = Clean(req.Activity),
                StartedAt = req.StartedAt.ToUniversalTime(), EndedAt = req.EndedAt.ToUniversalTime(), Note = Clean(req.Note), Source = "manual", UpdatedByName = me.DisplayName,
            };
            db.TimeEntries.Add(t);
            if (req.WorkOrderId is { } w && !await db.WorkOrderCrew.AnyAsync(c => c.WorkOrderId == w && c.UserId == userId))
                db.WorkOrderCrew.Add(new WorkOrderCrew { WorkOrderId = w, UserId = userId, UserName = user.DisplayName, How = "joined" });
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "time", t.Id.ToString(), $"Added past time for {user.DisplayName}");
            return Results.Created($"/api/time/entries/{t.Id}", new { id = t.Id });
        }).RequireAny();

        g.MapPut("/entries/{id:guid}", async (Guid id, TimeSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var t = await db.TimeEntries.FirstOrDefaultAsync(x => x.Id == id);
            if (t is null) return Results.NotFound();
            if (!(await TimeAccess.ForAsync(db, current)).CanManage(t.UserId)) return Validate.Problem("You can only edit time for people whose roles you manage.", 403);
            if (t.EndedAt is null) return Validate.Problem("Stop the clock before editing this entry.", 409);
            if (await CheckAsync(db, req, t.UserId, id) is { } err) return Validate.Problem(err);
            t.WorkOrderId = req.WorkOrderId; t.ProjectId = req.WorkOrderId is null ? req.ProjectId : null; t.Activity = Clean(req.Activity); t.StartedAt = req.StartedAt.ToUniversalTime(); t.EndedAt = req.EndedAt.ToUniversalTime();
            t.Note = Clean(req.Note); t.UpdatedAt = DateTime.UtcNow; t.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "time", id.ToString(), $"Edited time for {t.UserName}");
            return Results.Ok(new { id });
        }).RequireAny();

        g.MapDelete("/entries/{id:guid}", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var t = await db.TimeEntries.FirstOrDefaultAsync(x => x.Id == id);
            if (t is null) return Results.NotFound();
            if (!(await TimeAccess.ForAsync(db, current)).CanManage(t.UserId)) return Validate.Problem("You can only delete time for people whose roles you manage.", 403);
            db.TimeEntries.Remove(t);
            await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "time", id.ToString(), $"Deleted time for {t.UserName}");
            return Results.NoContent();
        }).RequireAny();

        // ---------- Corrections ----------
        g.MapPost("/entries/{id:guid}/corrections", async (Guid id, CorrectionSave req, TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            var t = await db.TimeEntries.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (t is null) return Results.NotFound();
            if (t.UserId != me.Id) return Validate.Problem("You can only ask to correct your own time.", 403);
            if (t.EndedAt is null) return Validate.Problem("Stop the clock first.", 409);
            if (Validate.Required(req.Reason, "Reason", 1000) is { } err) return Validate.Problem(err);
            if (await CheckAsync(db, new TimeSave(t.WorkOrderId, t.Activity, req.StartedAt, req.EndedAt, null, null, t.ProjectId), t.UserId, id) is { } e2) return Validate.Problem(e2);
            if (await db.TimeCorrections.AnyAsync(c => c.TimeEntryId == id && c.Status == CorrectionStatus.Pending)) return Validate.Problem("There's already a request waiting for this entry.", 409);
            var c = new TimeCorrection { TimeEntryId = id, UserId = me.Id, UserName = me.DisplayName, StartedAt = req.StartedAt.ToUniversalTime(), EndedAt = req.EndedAt.ToUniversalTime(), Reason = req.Reason.Trim(), OldStartedAt = t.StartedAt, OldEndedAt = t.EndedAt };
            db.TimeCorrections.Add(c);
            await db.SaveChangesAsync();
            return Results.Created($"/api/time/corrections/{c.Id}", new { id = c.Id });
        }).RequireAny();

        g.MapGet("/corrections", async (string? status, TorqdDb db, CurrentUser current) =>
        {
            var access = await TimeAccess.ForAsync(db, current);
            var q = db.TimeCorrections.AsNoTracking().AsQueryable();
            if (!access.All)
            {
                var me = access.MeId;
                var ids = access.ManagedUserIds;
                q = q.Where(c => c.UserId == me || ids.Contains(c.UserId));
            }
            if (!string.IsNullOrWhiteSpace(status)) q = q.Where(c => c.Status == status);
            return Results.Ok(await q.OrderByDescending(c => c.CreatedAt).Take(500).Select(c => new
            {
                c.Id, c.TimeEntryId, c.UserId, c.UserName, c.StartedAt, c.EndedAt, c.OldStartedAt, c.OldEndedAt, c.Reason, c.Status, c.DecidedByName, c.DecidedAt, c.DecisionNote, c.CreatedAt,
                workOrderNumber = db.TimeEntries.Where(t => t.Id == c.TimeEntryId).Join(db.WorkOrders, t => t.WorkOrderId, w => w.Id, (t, w) => w.Number).FirstOrDefault(),
            }).ToListAsync());
        }).RequireAny();

        g.MapPost("/corrections/{id:guid}/approve", async (Guid id, Decision req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var c = await db.TimeCorrections.FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            if (!(await TimeAccess.ForAsync(db, current)).CanManage(c.UserId)) return Validate.Problem("You can only decide corrections for people whose roles you manage.", 403);
            if (c.Status != CorrectionStatus.Pending) return Validate.Problem("This request was already decided.", 409);
            var t = await db.TimeEntries.FirstOrDefaultAsync(x => x.Id == c.TimeEntryId);
            if (t is null) return Validate.Problem("The time entry is gone.", 404);
            if (await CheckAsync(db, new TimeSave(t.WorkOrderId, t.Activity, c.StartedAt, c.EndedAt, null, null, t.ProjectId), t.UserId, t.Id) is { } err) return Validate.Problem(err);
            var me = (await current.GetAsync())!;
            t.StartedAt = c.StartedAt; t.EndedAt = c.EndedAt; t.UpdatedAt = DateTime.UtcNow; t.UpdatedByName = me.DisplayName;
            c.Status = CorrectionStatus.Approved; c.DecidedAt = DateTime.UtcNow; c.DecidedByName = me.DisplayName; c.DecisionNote = Clean(req.Note);
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "time", t.Id.ToString(), $"Approved a time correction for {c.UserName}");
            return Results.Ok(new { id });
        }).RequireAny();

        g.MapPost("/corrections/{id:guid}/reject", async (Guid id, Decision req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var c = await db.TimeCorrections.FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            if (!(await TimeAccess.ForAsync(db, current)).CanManage(c.UserId)) return Validate.Problem("You can only decide corrections for people whose roles you manage.", 403);
            if (c.Status != CorrectionStatus.Pending) return Validate.Problem("This request was already decided.", 409);
            if (Validate.Required(req.Note, "Reason", 1000) is { } err) return Validate.Problem(err);
            var me = (await current.GetAsync())!;
            c.Status = CorrectionStatus.Rejected; c.DecidedAt = DateTime.UtcNow; c.DecidedByName = me.DisplayName; c.DecisionNote = req.Note!.Trim();
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "time", c.TimeEntryId.ToString(), $"Rejected a time correction for {c.UserName}");
            return Results.Ok(new { id });
        }).RequireAny();
    }


    private static async Task<string?> CheckAsync(TorqdDb db, TimeSave r, Guid userId, Guid? exceptId)
    {
        var s = r.StartedAt.ToUniversalTime(); var e = r.EndedAt.ToUniversalTime();
        if (e <= s) return "The end has to be after the start.";
        if (e > DateTime.UtcNow.AddMinutes(5)) return "Time can't end in the future.";
        if ((e - s).TotalHours > 24) return "One entry can't be longer than 24 hours.";
        if (r.WorkOrderId is null && r.ProjectId is null && string.IsNullOrWhiteSpace(r.Activity)) return "Pick a work order or project, or say what the time was for.";
        if (r.WorkOrderId is null && r.ProjectId is { } p && !await db.Projects.AnyAsync(x => x.Id == p)) return "That project doesn't exist.";
        if ((r.Activity?.Length ?? 0) > 200 || (r.Note?.Length ?? 0) > 1000) return "That's too long.";
        if (r.WorkOrderId is { } w && !await db.WorkOrders.AnyAsync(x => x.Id == w)) return "That work order doesn't exist.";
        var now = DateTime.UtcNow;
        if (await db.TimeEntries.AnyAsync(t => t.UserId == userId && t.Id != exceptId && t.StartedAt < e && (t.EndedAt ?? now) > s))
            return "That overlaps other time for the same person.";
        return null;
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string Csv(string? s)
    {
        s ??= "";
        if (s.Length > 0 && "=+-@\t\r".Contains(s[0])) s = "'" + s;
        return s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
    }
}
