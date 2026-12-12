using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;
using static Torqd.Api.Quality.QmsRules;

namespace Torqd.Api.Quality;

public record CapaSave(string? Number, string? Title, string? Kind, string? Source, string? Severity, Guid? PartId, string? PartNumber,
    Guid? NcrId, Guid? ComplaintId, Guid? SupplierId, string? Team, string? Problem, string? Containment, string? RootCauseMethod,
    string? RootCause, string? EscapePoint, string? Verification, string? Prevention, string? Closure, string? OwnerName, DateOnly? DueDate,
    Guid? CustomerId = null);
public record CapaMove(string Status, string? Reason);
public record CapaActionSave(string? Kind, string? Description, string? OwnerName, DateOnly? DueDate);
public record ActionMove(string Status);

/// <summary>CAPA / 8D. Numbers are CAPA-year-xxxx, suggested and still editable.</summary>
public static class CapaEndpoints
{
    public static void MapCapa(this WebApplication app)
    {
        var g = app.MapGroup("/api/capa");

        g.MapGet("", async (string? status, string? q, TorqdDb db) =>
        {
            var rows = db.CapaRecords.AsNoTracking().AsQueryable();
            if (status == "open") rows = rows.Where(x => x.Status != "Closed" && x.Status != "Cancelled");
            else if (status == "overdue") { var today = DateOnly.FromDateTime(DateTime.UtcNow); rows = rows.Where(x => x.Status != "Closed" && x.Status != "Cancelled" && x.DueDate < today); }
            else if (!string.IsNullOrWhiteSpace(status)) rows = rows.Where(x => x.Status == status);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{SystemEndpoints.EscapeLike(q.Trim())}%";
                rows = rows.Where(x => EF.Functions.ILike(x.Number, like, "\\") || EF.Functions.ILike(x.Title, like, "\\") || EF.Functions.ILike(x.PartNumber ?? "", like, "\\"));
            }
            return Results.Ok(await rows.OrderByDescending(x => x.CreatedAt).Take(1000).ToListAsync());
        }).RequireAny(Permissions.CapaView);

        g.MapGet("/options", () => Results.Ok(new { kinds = CapaKinds, sources = CapaSources, severities = Severities, methods = RootCauseMethods, actionKinds = ActionKinds, moves = CapaMoves }))
            .RequireAny(Permissions.CapaView);

        g.MapGet("/parties", async (TorqdDb db) =>
        {
            var customers = await db.Customers.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.NameKey)
                .Select(c => new { c.Id, c.Name, c.IsHidden }).ToListAsync();
            var suppliers = await db.Suppliers.AsNoTracking().OrderBy(s => s.Name).Select(s => new { s.Id, s.Code, s.Name }).ToListAsync();
            return Results.Ok(new { customers, suppliers });
        }).RequireAny(Permissions.CapaView);

        g.MapGet("/{id:guid}", async (Guid id, TorqdDb db) =>
        {
            var c = await db.CapaRecords.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            var actions = await db.CapaActions.AsNoTracking().Where(a => a.CapaId == id).OrderBy(a => a.SortOrder).ThenBy(a => a.CreatedAt).ToListAsync();
            var ncr = c.NcrId is { } n ? await db.NcrRecords.AsNoTracking().Where(x => x.Id == n).Select(x => new { x.Id, x.Number, x.Status }).FirstOrDefaultAsync() : null;
            var complaint = c.ComplaintId is { } cc ? await db.Complaints.AsNoTracking().Where(x => x.Id == cc).Select(x => new { x.Id, x.Number, x.Status }).FirstOrDefaultAsync() : null;
            var supplier = c.SupplierId is { } s ? await db.Suppliers.AsNoTracking().Where(x => x.Id == s).Select(x => new { x.Id, x.Code, x.Name }).FirstOrDefaultAsync() : null;
            var customer = c.CustomerId is { } cust ? await db.Customers.AsNoTracking().Where(x => x.Id == cust).Select(x => new { x.Id, x.Name }).FirstOrDefaultAsync() : null;
            return Results.Ok(new { capa = c, actions, ncr, complaint, supplier, customer, next = CapaMoves.GetValueOrDefault(c.Status) ?? [] });
        }).RequireAny(Permissions.CapaView);

        g.MapPost("", async (CapaSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var me = (await current.GetAsync())!;
            var c = new CapaRecord { CreatedById = me.Id, CreatedByName = me.DisplayName, UpdatedByName = me.DisplayName };
            if (await ApplyAsync(db, c, req) is { } err) return Validate.Problem(err);
            if (string.IsNullOrWhiteSpace(c.Title)) return Validate.Problem("Type a title.");
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync("LOCK TABLE capa_records IN SHARE ROW EXCLUSIVE MODE");
            if (string.IsNullOrWhiteSpace(req.Number)) c.Number = NextNumber("CAPA", LocalYear(), await db.CapaRecords.Select(x => x.NumberKey).ToListAsync());
            c.NumberKey = c.Number.ToUpperInvariant();
            if (await db.CapaRecords.AnyAsync(x => x.NumberKey == c.NumberKey)) return Validate.Problem("That CAPA number is already used.", 409);
            db.CapaRecords.Add(c);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await audit.RecordAsync("create", "capa", c.Id.ToString(), $"Created {c.Number}");
            return Results.Created($"/api/capa/{c.Id}", new { id = c.Id, number = c.Number });
        }).RequireAny(Permissions.CapaEdit);

        g.MapPut("/{id:guid}", async (Guid id, CapaSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var c = await db.CapaRecords.FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            if (c.Status is "Closed" or "Cancelled") return Validate.Problem($"A {c.Status.ToLowerInvariant()} CAPA can't be edited. Reopen it first.", 409);
            if (await ApplyAsync(db, c, req) is { } err) return Validate.Problem(err);
            if (string.IsNullOrWhiteSpace(c.Title)) return Validate.Problem("Type a title.");
            var key = c.Number.ToUpperInvariant();
            if (key != c.NumberKey && await db.CapaRecords.AnyAsync(x => x.NumberKey == key && x.Id != id)) return Validate.Problem("That CAPA number is already used.", 409);
            c.NumberKey = key;
            c.UpdatedAt = DateTime.UtcNow; c.UpdatedByName = (await current.GetAsync())!.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "capa", c.Id.ToString(), $"Edited {c.Number}");
            return Results.Ok(new { id = c.Id });
        }).RequireAny(Permissions.CapaEdit);

        g.MapPost("/{id:guid}/status", async (Guid id, CapaMove req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var c = await db.CapaRecords.FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            var perms = await current.PermissionsAsync();
            var needsClose = req.Status == "Closed" || c.Status == "Closed";
            if (needsClose && !perms.Contains(Permissions.CapaClose)) return Validate.Problem("Closing or reopening a CAPA needs the Verify and close CAPAs permission.", 403);
            if (req.Status == "Cancelled" && string.IsNullOrWhiteSpace(req.Reason)) return Validate.Problem("Type the reason for cancelling.");
            var actions = await db.CapaActions.Where(a => a.CapaId == id).ToListAsync();
            if (CapaBlock(c, actions, req.Status) is { } why) return Validate.Problem(why, 409);
            var me = (await current.GetAsync())!;
            var from = c.Status;
            c.Status = req.Status;
            if (req.Status == "Closed") { c.ClosedAt = DateTime.UtcNow; c.ClosedByName = me.DisplayName; }
            else { c.ClosedAt = null; c.ClosedByName = null; }
            c.UpdatedAt = DateTime.UtcNow; c.UpdatedByName = me.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("status", "capa", c.Id.ToString(), $"{c.Number}: {from} → {c.Status}{(string.IsNullOrWhiteSpace(req.Reason) ? "" : $" ({req.Reason.Trim()})")}");
            return Results.Ok(new { status = c.Status });
        }).RequireAny(Permissions.CapaEdit, Permissions.CapaClose);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var c = await db.CapaRecords.FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            await db.Complaints.Where(x => x.CapaId == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.CapaId, (Guid?)null));
            db.CapaRecords.Remove(c);
            await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "capa", id.ToString(), $"Deleted {c.Number}");
            return Results.NoContent();
        }).RequireAny(Permissions.CapaDelete);

        // ---- actions ------------------------------------------------------
        g.MapPost("/{id:guid}/actions", async (Guid id, CapaActionSave req, TorqdDb db, AuditTrail audit) =>
        {
            var c = await db.CapaRecords.FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            if (c.Status is "Closed" or "Cancelled") return Validate.Problem("Reopen the CAPA to add actions.", 409);
            if (Pick(req.Kind, ActionKinds, "Kind") is { } e1) return Validate.Problem(e1);
            if (string.IsNullOrWhiteSpace(req.Description)) return Validate.Problem("Describe the action.");
            var order = await db.CapaActions.Where(a => a.CapaId == id).CountAsync();
            var a = new CapaAction { CapaId = id, Kind = req.Kind ?? "Corrective", Description = req.Description.Trim(), OwnerName = Clean(req.OwnerName), DueDate = req.DueDate, SortOrder = order };
            db.CapaActions.Add(a);
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "capa", id.ToString(), $"{c.Number}: added {a.Kind.ToLowerInvariant()} action");
            return Results.Ok(new { id = a.Id });
        }).RequireAny(Permissions.CapaEdit);

        g.MapPut("/{id:guid}/actions/{aid:guid}", async (Guid id, Guid aid, CapaActionSave req, TorqdDb db) =>
        {
            var a = await db.CapaActions.FirstOrDefaultAsync(x => x.Id == aid && x.CapaId == id);
            if (a is null) return Results.NotFound();
            if (a.Status == "Verified") return Validate.Problem("A verified action can't be changed.", 409);
            if (Pick(req.Kind, ActionKinds, "Kind") is { } e1) return Validate.Problem(e1);
            if (req.Kind is not null) a.Kind = req.Kind;
            if (!string.IsNullOrWhiteSpace(req.Description)) a.Description = req.Description.Trim();
            a.OwnerName = Clean(req.OwnerName); a.DueDate = req.DueDate;
            await db.SaveChangesAsync();
            return Results.Ok(new { id = a.Id });
        }).RequireAny(Permissions.CapaEdit);

        g.MapPost("/{id:guid}/actions/{aid:guid}/status", async (Guid id, Guid aid, ActionMove req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var a = await db.CapaActions.FirstOrDefaultAsync(x => x.Id == aid && x.CapaId == id);
            if (a is null) return Results.NotFound();
            var perms = await current.PermissionsAsync();
            var me = (await current.GetAsync())!;
            switch (req.Status)
            {
                case "Done" when a.Status == "Open": a.Status = "Done"; a.DoneAt = DateTime.UtcNow; break;
                case "Verified" when a.Status == "Done":
                    if (!perms.Contains(Permissions.CapaClose)) return Validate.Problem("Verifying an action needs the Verify and close CAPAs permission.", 403);
                    a.Status = "Verified"; a.VerifiedAt = DateTime.UtcNow; a.VerifiedByName = me.DisplayName; break;
                case "Open" when a.Status != "Open": a.Status = "Open"; a.DoneAt = null; a.VerifiedAt = null; a.VerifiedByName = null; break;
                default: return Validate.Problem($"An action that is {a.Status} can't be moved to {req.Status}.", 409);
            }
            await db.SaveChangesAsync();
            await audit.RecordAsync("status", "capa", id.ToString(), $"Action {a.Description[..Math.Min(40, a.Description.Length)]}: {a.Status}");
            return Results.Ok(new { status = a.Status });
        }).RequireAny(Permissions.CapaEdit, Permissions.CapaClose);

        g.MapDelete("/{id:guid}/actions/{aid:guid}", async (Guid id, Guid aid, TorqdDb db) =>
        {
            var a = await db.CapaActions.FirstOrDefaultAsync(x => x.Id == aid && x.CapaId == id);
            if (a is null) return Results.NotFound();
            if (a.Status == "Verified") return Validate.Problem("A verified action can't be deleted.", 409);
            db.CapaActions.Remove(a);
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAny(Permissions.CapaDelete);
    }

    static async Task<string?> ApplyAsync(TorqdDb db, CapaRecord c, CapaSave s)
    {
        if ((Pick(s.Kind, CapaKinds, "Kind") ?? Pick(s.Source, CapaSources, "Source") ?? Pick(s.Severity, Severities, "Severity") ?? Pick(s.RootCauseMethod, RootCauseMethods, "Root cause method")) is { } bad) return bad;
        if (!string.IsNullOrWhiteSpace(s.Number)) c.Number = s.Number.Trim();
        if (c.Number.Length > 20) return "The number can be up to 20 characters.";
        if (s.Title is not null) c.Title = s.Title.Trim();
        if (c.Title.Length > 300) return "The title can be up to 300 characters.";
        if (s.Kind is not null) c.Kind = s.Kind;
        if (s.Source is not null) c.Source = s.Source;
        c.Severity = Clean(s.Severity);
        if (s.PartId is { } pid)
        {
            var p = await db.Parts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == pid);
            if (p is null) return "That part isn't in the Part Master.";
            c.PartId = pid; c.PartNumber = Clean(s.PartNumber) ?? p.PartNumber;
        }
        else { c.PartId = null; c.PartNumber = Clean(s.PartNumber); }
        if (s.NcrId is { } nid && !await db.NcrRecords.AnyAsync(x => x.Id == nid)) return "That NCR doesn't exist.";
        if (s.ComplaintId is { } cid && !await db.Complaints.AnyAsync(x => x.Id == cid)) return "That complaint doesn't exist.";
        if (s.SupplierId is { } sid && !await db.Suppliers.AnyAsync(x => x.Id == sid)) return "That supplier doesn't exist.";
        if (s.CustomerId is { } cust && !await db.Customers.AnyAsync(x => x.Id == cust)) return "That customer doesn't exist.";
        c.NcrId = s.NcrId; c.ComplaintId = s.ComplaintId; c.SupplierId = s.SupplierId; c.CustomerId = s.CustomerId;
        c.Team = Clean(s.Team); c.Problem = Clean(s.Problem); c.Containment = Clean(s.Containment);
        c.RootCauseMethod = Clean(s.RootCauseMethod); c.RootCause = Clean(s.RootCause); c.EscapePoint = Clean(s.EscapePoint);
        c.Verification = Clean(s.Verification); c.Prevention = Clean(s.Prevention); c.Closure = Clean(s.Closure);
        c.OwnerName = Clean(s.OwnerName); c.DueDate = s.DueDate;
        return null;
    }
}
