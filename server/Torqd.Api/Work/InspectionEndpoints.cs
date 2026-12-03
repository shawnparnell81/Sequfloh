using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Engineering;
using Torqd.Api.Services;

namespace Torqd.Api.Work;

public static class InspStatus
{
    public const string Open = "Open";
    public const string InProgress = "In progress";
    public const string Done = "Done";
    public const string Cancelled = "Cancelled";
    public static readonly string[] All = [Open, InProgress, Done, Cancelled];
}

/// <summary>A request from anyone to have parts inspected. It can be turned into a work order, which carries its fields over.</summary>
public class InspectionRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public string NumberKey { get; set; } = "";
    public Guid? PartId { get; set; }
    public string? PartNumber { get; set; }
    public string? PartDescription { get; set; }
    public int? Quantity { get; set; }
    public string? Reason { get; set; }
    public string? Requirement { get; set; }
    public Guid? WorkInstructionId { get; set; }
    public DateOnly? RequestedDate { get; set; }
    public string Priority { get; set; } = "Normal";
    public string Status { get; set; } = InspStatus.Open;
    public Guid RequestedById { get; set; }
    public string RequestedByName { get; set; } = "";
    public Guid? AssignedUserId { get; set; }
    public string? AssignedUserName { get; set; }
    public Guid? ProjectId { get; set; }
    public bool Include8D { get; set; }
    public Guid? WorkOrderId { get; set; }
    public string? WorkOrderNumber { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
}

public record InspSave(Guid? PartId, int? Quantity, string? Reason, string? Requirement, Guid? WorkInstructionId, DateOnly? RequestedDate, string? Priority, Guid? ProjectId, bool Include8D, string? PartNumber = null);
public record InspStatusSave(string Status);
public record InspAssign(Guid? UserId);
public record InspConvert(Guid TypeId);
public record PrioritiesSave(List<string> Items);

/// <summary>Inspection requests, and the Admin's priority list shared with work orders.</summary>
public static class InspectionEndpoints
{
    public const string PrioritiesKey = "lists.priorities";
    static readonly string[] DefaultPriorities = ["Urgent", "High", "Normal", "Low"];

    /// <summary>Highest first, as the Admin lists them.</summary>
    public static async Task<List<string>> PrioritiesAsync(TorqdDb db)
    {
        var v = await db.Settings.AsNoTracking().Where(s => s.Key == PrioritiesKey).Select(s => s.Value).FirstOrDefaultAsync();
        var list = (v ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        return list.Count > 0 ? list : [.. DefaultPriorities];
    }

    public static async Task<string?> CheckPriorityAsync(TorqdDb db, string? p) =>
        string.IsNullOrWhiteSpace(p) || (await PrioritiesAsync(db)).Contains(p.Trim()) ? null : "Pick a priority from the list.";

    public static void MapInspections(this WebApplication app)
    {
        app.MapGet("/api/lists/priorities", async (TorqdDb db) => Results.Ok(await PrioritiesAsync(db))).RequireAny();
        app.MapPut("/api/lists/priorities", async (PrioritiesSave req, TorqdDb db, AuditTrail audit) =>
        {
            var items = (req.Items ?? []).Select(x => x?.Trim() ?? "").Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (items.Count == 0) return Validate.Problem("Keep at least one priority.");
            if (items.Any(x => x.Length > 50)) return Validate.Problem("A priority can be at most 50 characters.");
            var s = await db.Settings.FirstOrDefaultAsync(x => x.Key == PrioritiesKey);
            if (s is null) db.Settings.Add(s = new AppSetting { Key = PrioritiesKey });
            s.Value = string.Join("\n", items);
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "settings", PrioritiesKey, "Changed the priority list");
            return Results.Ok(items);
        }).RequireAny(Permissions.WoTypes);

        var g = app.MapGroup("/api/inspections");

        g.MapGet("", async (string? status, string? q, TorqdDb db) =>
        {
            var rows = db.InspectionRequests.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(status)) rows = status == "open" ? rows.Where(x => x.Status == InspStatus.Open || x.Status == InspStatus.InProgress) : rows.Where(x => x.Status == status);
            if (!string.IsNullOrWhiteSpace(q)) { var t = q.Trim().ToLower(); rows = rows.Where(x => x.Number.ToLower().Contains(t) || (x.PartNumber ?? "").ToLower().Contains(t) || (x.Reason ?? "").ToLower().Contains(t)); }
            var list = await rows.ToListAsync();
            var pr = await PrioritiesAsync(db);
            int Rank(string p) { var i = pr.IndexOf(p); return i < 0 ? pr.Count : i; }
            return Results.Ok(list
                .OrderBy(x => x.Status is InspStatus.Done or InspStatus.Cancelled ? 1 : 0).ThenBy(x => Rank(x.Priority)).ThenBy(x => x.CreatedAt)
                .Select(Dto));
        }).RequireAny(Permissions.InspView);

        g.MapGet("/{id:guid}", async (Guid id, TorqdDb db) =>
            await db.InspectionRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) is { } r ? Results.Ok(await DetailAsync(db, r)) : Results.NotFound()).RequireAny(Permissions.InspView);

        g.MapPost("", async (InspSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var me = (await current.GetAsync())!;
            var r = new InspectionRequest { RequestedById = me.Id, RequestedByName = me.DisplayName, UpdatedByName = me.DisplayName };
            if (await ApplyAsync(db, r, req) is { } err) return Validate.Problem(err);
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync("LOCK TABLE inspection_requests IN SHARE ROW EXCLUSIVE MODE");
            var b = WorkOrderEndpoints.NumberBase("IR", r.PartNumber, DateTime.UtcNow);
            var key = b.ToUpperInvariant();
            var taken = (await db.InspectionRequests.Where(x => x.NumberKey == key || x.NumberKey.StartsWith(key + "-")).Select(x => x.NumberKey).ToListAsync()).ToHashSet();
            var n = b;
            for (var i = 2; taken.Contains(n.ToUpperInvariant()); i++) n = $"{b}-{i}";
            r.Number = n; r.NumberKey = n.ToUpperInvariant();
            db.InspectionRequests.Add(r);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await audit.RecordAsync("create", "inspection", r.Id.ToString(), $"Created inspection request {r.Number}");
            return Results.Created($"/api/inspections/{r.Id}", new { id = r.Id, number = r.Number });
        }).RequireAny(Permissions.InspCreate);

        g.MapPut("/{id:guid}", async (Guid id, InspSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var r = await db.InspectionRequests.FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            if (await ApplyAsync(db, r, req) is { } err) return Validate.Problem(err);
            r.UpdatedAt = DateTime.UtcNow; r.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "inspection", id.ToString(), $"Edited inspection request {r.Number}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.InspManage);

        g.MapPost("/{id:guid}/status", async (Guid id, InspStatusSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var r = await db.InspectionRequests.FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            if (!InspStatus.All.Contains(req.Status)) return Validate.Problem("Pick a status from the list.");
            r.Status = req.Status; r.UpdatedAt = DateTime.UtcNow; r.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "inspection", id.ToString(), $"Set {r.Number} to {r.Status}");
            return Results.Ok(new { id, r.Status });
        }).RequireAny(Permissions.InspManage);

        g.MapPost("/{id:guid}/assign", async (Guid id, InspAssign req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var r = await db.InspectionRequests.FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            User? u = null;
            if (req.UserId is { } uid && (u = await db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == uid && x.IsActive)) is null) return Validate.Problem("That person isn't active.");
            r.AssignedUserId = u?.Id; r.AssignedUserName = u?.DisplayName;
            r.UpdatedAt = DateTime.UtcNow; r.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "inspection", id.ToString(), u is null ? $"Unassigned {r.Number}" : $"Assigned {r.Number} to {u.DisplayName}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.InspManage);

        g.MapPost("/{id:guid}/convert", async (Guid id, InspConvert req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var r = await db.InspectionRequests.FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            if (r.WorkOrderId is not null) return Validate.Problem($"This request is already work order {r.WorkOrderNumber}.", 409);
            if (!await current.HasAsync(Permissions.WoCreate)) return Validate.Problem("You also need permission to create work orders.", 403);
            var me = (await current.GetAsync())!;
            var title = $"Inspection {r.Number}" + (string.IsNullOrWhiteSpace(r.Reason) ? "" : $": {r.Reason}");
            if (title.Length > 300) title = title[..300];
            var notes = string.Join("\n", new[] { r.Requirement is null ? null : $"Requirement: {r.Requirement}", r.RequestedDate is null ? null : $"Requested for {r.RequestedDate:yyyy-MM-dd}" }.Where(x => x is not null));
            var (wo, err) = await WorkOrderEndpoints.CreateAsync(db, me, req.TypeId, title, r.PartId, r.Quantity, notes.Length == 0 ? null : notes, r.WorkInstructionId, r.ProjectId, r.Priority, r.Include8D, r.PartNumber);
            if (wo is null) return Validate.Problem(err ?? "The work order couldn't be made.");
            r.WorkOrderId = wo.Id; r.WorkOrderNumber = wo.Number;
            if (r.Status == InspStatus.Open) r.Status = InspStatus.InProgress;
            r.UpdatedAt = DateTime.UtcNow; r.UpdatedByName = me.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "work-order", wo.Id.ToString(), $"Created work order {wo.Number} from inspection request {r.Number}");
            return Results.Ok(new { id = wo.Id, number = wo.Number });
        }).RequireAny(Permissions.InspManage);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit, Files.FileService files) =>
        {
            var r = await db.InspectionRequests.FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            var attached = await db.Files.Where(f => f.Scope == ImportEndpoints.InspectionScope && f.OwnerId == id).ToListAsync();
            db.InspectionRequests.Remove(r);
            await db.SaveChangesAsync();
            foreach (var f in attached) await files.DeleteFileAsync(f, default);
            await audit.RecordAsync("delete", "inspection", id.ToString(), $"Deleted inspection request {r.Number}");
            return Results.NoContent();
        }).RequireAny(Permissions.InspManage);
    }

    static async Task<string?> ApplyAsync(TorqdDb db, InspectionRequest r, InspSave s)
    {
        if (s.PartId is null) return "Pick the part.";
        var part = await db.Parts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == s.PartId);
        if (part is null) return "That part doesn't exist.";
        if (s.Quantity is < 0 or > 10_000_000) return "Quantity must be zero or more.";
        if ((s.Reason?.Length ?? 0) > 300 || (s.Requirement?.Length ?? 0) > 2000) return "That's too long.";
        if (await CheckPriorityAsync(db, s.Priority) is { } perr) return perr;
        if (s.WorkInstructionId is { } wi && !await db.WorkInstructions.AnyAsync(x => x.Id == wi)) return "That work instruction isn't available.";
        if (s.ProjectId is { } pj && !await db.Projects.AnyAsync(x => x.Id == pj)) return "That project doesn't exist.";
        r.PartId = part.Id; r.PartNumber = PartNumbers.NumberOnPart(part, s.PartNumber) ?? part.PartNumber; r.PartDescription = part.Description;
        r.Quantity = s.Quantity; r.Reason = Clean(s.Reason); r.Requirement = Clean(s.Requirement);
        r.WorkInstructionId = s.WorkInstructionId; r.RequestedDate = s.RequestedDate; r.ProjectId = s.ProjectId; r.Include8D = s.Include8D;
        r.Priority = string.IsNullOrWhiteSpace(s.Priority) ? "Normal" : s.Priority.Trim();
        return null;
    }

    static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    static object Dto(InspectionRequest x) => new
    {
        x.Id, x.Number, x.PartId, x.PartNumber, x.PartDescription, x.Quantity, x.Reason, x.Priority, x.Status, x.RequestedByName, x.AssignedUserId, x.AssignedUserName,
        x.WorkOrderId, x.WorkOrderNumber, x.CreatedAt, x.RequestedDate,
    };

    static async Task<object> DetailAsync(TorqdDb db, InspectionRequest x) => new
    {
        x.Id, x.Number, x.PartId, x.PartNumber, x.PartDescription, x.Quantity, x.Reason, x.Requirement, x.RequestedDate, x.Priority, x.Status,
        x.RequestedById, x.RequestedByName, x.AssignedUserId, x.AssignedUserName, x.ProjectId, x.Include8D, x.WorkOrderId, x.WorkOrderNumber,
        x.WorkInstructionId, x.CreatedAt, x.UpdatedAt, x.UpdatedByName,
        workInstruction = x.WorkInstructionId is { } w ? await db.WorkInstructions.AsNoTracking().Where(i => i.Id == w).Select(i => new { i.Id, i.Number, i.Title }).FirstOrDefaultAsync() : null,
        project = x.ProjectId is { } p ? await db.Projects.AsNoTracking().Where(i => i.Id == p).Select(i => new { i.Id, i.Name }).FirstOrDefaultAsync() : null,
    };
}
