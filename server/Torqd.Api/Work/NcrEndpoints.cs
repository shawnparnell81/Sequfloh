using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Engineering;
using Torqd.Api.Endpoints;
using Torqd.Api.Files;
using Torqd.Api.Services;

namespace Torqd.Api.Work;

public record NcrSave(Guid? PartId, string? PartNumber, Guid? DrawingId, int? QuantityAffected, string? Found, string? FoundByName, string? Number, DateOnly? FoundOn = null);
public record NcrDecision(string? Repairable, string? Disposition, string? Reason);
public record NcrRepair(Guid TypeId, Guid? AssignedUserId = null, Guid? SiteId = null);

/// <summary>Non-conformance records. Numbers are NCR-year-xxxx, suggested and still editable. The repair answer is a permission, not a role.</summary>
public static partial class NcrEndpoints
{
    public const string Scope = "ncr";
    public const string DecisionsKey = "ncr-decisions";
    public static readonly string[] RepairableAnswers = ["Yes", "No", "Not sure"];

    [GeneratedRegex(@"^NCR-(\d{4})-(\d{4})$")]
    private static partial Regex NumberShape();

    public static void MapNcrs(this WebApplication app)
    {
        var g = app.MapGroup("/api/ncr");

        g.MapGet("", async (string? status, TorqdDb db) =>
        {
            var rows = db.NcrRecords.AsNoTracking().AsQueryable();
            if (status == "open") rows = rows.Where(x => x.Status == "Open");
            else if (status == "needs-decision") rows = rows.Where(x => x.Repairable == null || x.Repairable == "Not sure");
            else if (!string.IsNullOrWhiteSpace(status)) rows = rows.Where(x => x.Status == status);
            var list = await rows.OrderBy(x => x.CreatedAt).ToListAsync();
            return Results.Ok(list.Select(Dto));
        }).RequireAny(Permissions.NcrView);

        g.MapGet("/drawings", async (string? q, TorqdDb db) =>
        {
            if (string.IsNullOrWhiteSpace(q)) return Results.Ok(Array.Empty<object>());
            var like = $"%{SystemEndpoints.EscapeLike(q.Trim())}%";
            var rows = await db.Drawings.AsNoTracking().Where(d => EF.Functions.ILike(d.DrawingNumber, like, "\\") || EF.Functions.ILike(d.Title ?? "", like, "\\"))
                .OrderBy(d => d.NumberKey).Take(25).Select(d => new { d.Id, d.DrawingNumber, d.Title }).ToListAsync();
            return Results.Ok(rows);
        }).RequireAny(Permissions.NcrCreate, Permissions.NcrEdit, Permissions.NcrView);

        g.MapGet("/needs-decision", async (TorqdDb db) =>
        {
            var ncrs = await db.NcrRecords.AsNoTracking().Where(x => x.Repairable == null || x.Repairable == "Not sure").OrderBy(x => x.CreatedAt).ToListAsync();
            var fai = await db.WorkOrders.AsNoTracking().Where(x => x.Status == WoStatus.FaiReview)
                .OrderBy(x => x.FaiResultAt).Select(x => new { x.Id, x.Number, x.Title, x.PartNumber, x.Status, x.FaiResultNote }).ToListAsync();
            return Results.Ok(new { ncrs = ncrs.Select(Dto), fai });
        }).RequireAny(Permissions.NcrView);

        g.MapGet("/{id:guid}", async (Guid id, TorqdDb db) =>
            await db.NcrRecords.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) is { } r ? Results.Ok(await DetailAsync(db, r)) : Results.NotFound())
            .RequireAny(Permissions.NcrView);

        g.MapPost("", async (NcrSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var me = (await current.GetAsync())!;
            var r = new NcrRecord { CreatedById = me.Id, CreatedByName = me.DisplayName, UpdatedByName = me.DisplayName };
            if (await ApplyAsync(db, r, req) is { } err) return Validate.Problem(err);
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync("LOCK TABLE ncr_records IN SHARE ROW EXCLUSIVE MODE");
            if (string.IsNullOrWhiteSpace(req.Number)) r.Number = await NextNumberAsync(db);
            r.NumberKey = r.Number.ToUpperInvariant();
            if (await db.NcrRecords.AnyAsync(x => x.NumberKey == r.NumberKey)) return Validate.Problem("That NCR number is already used.", 409);
            db.NcrRecords.Add(r);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await audit.RecordAsync("create", "ncr", r.Id.ToString(), $"Created {r.Number}");
            return Results.Created($"/api/ncr/{r.Id}", new { id = r.Id, number = r.Number });
        }).RequireAny(Permissions.NcrCreate);

        g.MapPut("/{id:guid}", async (Guid id, NcrSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var r = await db.NcrRecords.FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            if (await ApplyAsync(db, r, req) is { } err) return Validate.Problem(err);
            if (!string.IsNullOrWhiteSpace(req.Number))
            {
                var key = r.Number.ToUpperInvariant();
                if (await db.NcrRecords.AnyAsync(x => x.NumberKey == key && x.Id != id)) return Validate.Problem("That NCR number is already used.", 409);
                r.NumberKey = key;
            }
            r.UpdatedAt = DateTime.UtcNow; r.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "ncr", id.ToString(), $"Edited {r.Number}");
            return Results.Ok(new { id, r.Number });
        }).RequireAny(Permissions.NcrEdit);

        g.MapPost("/{id:guid}/decision", async (Guid id, NcrDecision req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var r = await db.NcrRecords.FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            var answer = RepairableAnswers.FirstOrDefault(a => string.Equals(a, req.Repairable?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (answer is null) return Validate.Problem("Answer Yes, No, or Not sure.");
            string? disposition = null;
            string? reason = string.IsNullOrWhiteSpace(req.Reason) ? null : req.Reason.Trim();
            if (reason?.Length > 2000) return Validate.Problem("Keep the reason to 2000 characters.");
            if (answer == "Yes")
            {
                disposition = "Repair";
            }
            else if (answer == "No")
            {
                disposition = await ActiveLabelAsync(db, DecisionsKey, req.Disposition);
                if (disposition is null) return Validate.Problem("Pick a disposition from the list.");
                if (reason is null) return Validate.Problem("Type the reason for that disposition.");
            }
            var me = (await current.GetAsync())!;
            r.Repairable = answer; r.Disposition = disposition; r.DispositionReason = answer == "No" ? reason : null;
            r.DecidedById = me.Id; r.DecidedByName = me.DisplayName; r.DecidedAt = DateTime.UtcNow;
            r.Status = answer == "Not sure" ? "Open" : "Decided";
            r.UpdatedAt = DateTime.UtcNow; r.UpdatedByName = me.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "ncr", id.ToString(), $"{me.DisplayName} answered {answer} on {r.Number}" + (disposition is null ? "" : $" · {disposition}"));
            return Results.Ok(new { id, r.Repairable, r.Disposition, r.Status });
        }).RequireAny(Permissions.NcrDecide);

        g.MapPost("/{id:guid}/repair", async (Guid id, NcrRepair req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var r = await db.NcrRecords.FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            if (r.Repairable != "Yes") return Validate.Problem("A repair order is offered when the answer is Yes.", 409);
            if (r.WorkOrderId is not null) return Validate.Problem($"This NCR is already repair order {r.WorkOrderNumber}.", 409);
            if (!await current.HasAsync(Permissions.WoCreate)) return Validate.Problem("You also need permission to create work orders.", 403);
            var type = await db.WorkOrderTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.TypeId && t.IsActive && t.Kind == WoKind.Repair);
            if (type is null) return Validate.Problem("Pick a repair work order type that is turned on.");
            var me = (await current.GetAsync())!;
            var profile = r.PartId is { } pid ? await db.RepairProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.PartId == pid) : null;
            var title = $"Repair {r.Number}";
            var notes = string.IsNullOrWhiteSpace(r.Found) ? null : r.Found;
            var (wo, err) = await WorkOrderEndpoints.CreateAsync(db, me, type.Id, title, r.PartId, r.QuantityAffected, notes, profile?.WorkInstructionId, null, "Normal", false, r.PartNumber, siteId: req.SiteId, assignedUserId: req.AssignedUserId);
            if (wo is null) return Validate.Problem(err ?? "The repair order couldn't be made.");
            if (profile is not null)
            {
                var lines = await db.RepairProfileParts.AsNoTracking().Where(p => p.ProfileId == profile.Id).OrderBy(p => p.Seq).ToListAsync();
                for (var i = 0; i < lines.Count; i++)
                    db.WorkOrderParts.Add(new WorkOrderPart { WorkOrderId = wo.Id, Seq = i + 1, PartNumber = lines[i].PartNumber, Description = lines[i].Description, Quantity = lines[i].Quantity, Notes = lines[i].Notes });
            }
            r.WorkOrderId = wo.Id; r.WorkOrderNumber = wo.Number;
            r.UpdatedAt = DateTime.UtcNow; r.UpdatedByName = me.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "work-order", wo.Id.ToString(), $"Created repair order {wo.Number} from {r.Number}");
            return Results.Ok(new { id = wo.Id, number = wo.Number });
        }).RequireAny(Permissions.NcrDecide);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit, FileService files) =>
        {
            var r = await db.NcrRecords.FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            var attached = await db.Files.Where(f => f.Scope == Scope && f.OwnerId == id).ToListAsync();
            db.NcrRecords.Remove(r);
            await db.SaveChangesAsync();
            foreach (var f in attached) await files.DeleteFileAsync(f, default);
            await audit.RecordAsync("delete", "ncr", id.ToString(), $"Deleted {r.Number}");
            return Results.NoContent();
        }).RequireAny(Permissions.NcrDelete);

        var files = app.MapGroup("/api/ncr/{id:guid}/files");
        files.MapGet("", async (Guid id, TorqdDb db) =>
            Results.Ok(await db.Files.AsNoTracking().Where(f => f.Scope == Scope && f.OwnerId == id).OrderBy(f => f.NameKey)
                .Select(f => new { f.Id, f.Name, f.Size, f.CreatedAt, f.CreatedByName }).ToListAsync())).RequireAny(Permissions.NcrView);
        files.MapGet("/{fileId:guid}", async (Guid id, Guid fileId, bool? inline, TorqdDb db, IFileStore store, CancellationToken ct) =>
        {
            var f = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == fileId && x.Scope == Scope && x.OwnerId == id, ct);
            if (f is null) return Results.NotFound();
            var v = await db.FileVersions.AsNoTracking().FirstAsync(x => x.FileId == f.Id && x.Number == f.CurrentVersion, ct);
            return Results.File(await store.OpenReadAsync(v.StorageKey, ct), f.ContentType, inline == true ? null : f.Name);
        }).RequireAny(Permissions.NcrView);
        files.MapPost("", async (Guid id, HttpRequest request, TorqdDb db, FileService filesSvc, CurrentUser current, CancellationToken ct) =>
        {
            if (!await db.NcrRecords.AnyAsync(x => x.Id == id, ct)) return Results.NotFound();
            if (!request.HasFormContentType) return Validate.Problem("Send the photo as a form upload.");
            var file = request.Form.Files.FirstOrDefault();
            if (file is null) return Validate.Problem("Choose a file.");
            var name = Path.GetFileName(file.FileName);
            var ext = Path.GetExtension(name).ToLowerInvariant();
            if (!new[] { ".png", ".jpg", ".jpeg", ".gif", ".webp", ".pdf" }.Contains(ext)) return Validate.Problem("Photos are png, jpg, gif, webp or pdf.");
            if (file.Length > 10L * 1024 * 1024) return Validate.Problem("Each photo can be up to 10 MB.");
            await using var s = file.OpenReadStream();
            var added = await filesSvc.AddOwnedAsync(Scope, id, null, name, s, await FileEndpoints.ActorAsync(current), "Photo on the NCR", ct);
            if (added.File is null || added.Outcome != "created") return Validate.Problem(added.Message ?? "Couldn't attach it.", added.Outcome == "conflict" ? 409 : 400);
            return Results.Ok(new { id = added.File.Id });
        }).RequireAny(Permissions.NcrCreate, Permissions.NcrEdit);
    }

    public static async Task<string> NextNumberAsync(TorqdDb db)
    {
        var year = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, FindZone()).Year;
        var prefix = $"NCR-{year}-";
        var taken = await db.NcrRecords.Where(x => x.NumberKey.StartsWith(prefix)).Select(x => x.NumberKey).ToListAsync();
        var max = 0;
        foreach (var key in taken)
            if (int.TryParse(key[prefix.Length..], out var n) && n > max) max = n;
        return prefix + (max + 1).ToString("0000");
    }

    static TimeZoneInfo FindZone() { try { return TimeZoneInfo.FindSystemTimeZoneById("America/New_York"); } catch { return TimeZoneInfo.Utc; } }

    static async Task<string?> ApplyAsync(TorqdDb db, NcrRecord r, NcrSave s)
    {
        if (s.QuantityAffected is < 0 or > 10_000_000) return "Quantity affected must be zero or more.";
        if ((s.Found?.Length ?? 0) > 4000) return "Keep what was found to 4000 characters.";
        if ((s.FoundByName?.Length ?? 0) > 200) return "Keep the name to 200 characters.";
        if (!string.IsNullOrWhiteSpace(s.Number))
        {
            var number = s.Number.Trim().ToUpperInvariant();
            if (!NumberShape().IsMatch(number)) return "NCR numbers are NCR-year-xxxx, for example NCR-2026-0001.";
            r.Number = number;
        }
        if (s.PartId is { } pid)
        {
            var part = await db.Parts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pid);
            if (part is null) return "That part doesn't exist.";
            r.PartId = part.Id; r.PartNumber = PartNumbers.NumberOnPart(part, s.PartNumber) ?? part.PartNumber; r.PartDescription = part.Description;
        }
        else { r.PartId = null; r.PartNumber = null; r.PartDescription = null; }
        if (s.DrawingId is { } did)
        {
            if (!await db.Drawings.AnyAsync(d => d.Id == did)) return "That drawing doesn't exist.";
            r.DrawingId = did;
        }
        else r.DrawingId = null;
        r.QuantityAffected = s.QuantityAffected;
        r.Found = string.IsNullOrWhiteSpace(s.Found) ? null : s.Found.Trim();
        r.FoundByName = string.IsNullOrWhiteSpace(s.FoundByName) ? null : s.FoundByName.Trim();
        r.FoundOn = s.FoundOn;
        return null;
    }

    public static async Task<string?> ActiveLabelAsync(TorqdDb db, string key, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        var labels = await db.DropdownLists.AsNoTracking().Where(l => l.Key == key).SelectMany(l => l.Values).Where(x => x.IsActive).Select(x => x.Label).ToListAsync();
        return labels.FirstOrDefault(l => string.Equals(l, v, StringComparison.OrdinalIgnoreCase));
    }

    static object Dto(NcrRecord x) => new
    {
        x.Id, x.Number, x.PartId, x.PartNumber, x.PartDescription, x.DrawingId, x.QuantityAffected, x.Found, x.FoundByName, x.FoundOn,
        x.Repairable, x.Disposition, x.Status, x.WorkOrderId, x.WorkOrderNumber, x.InspectionRequestId, x.SourceWorkOrderId, x.SourceType, x.SourceId, x.CreatedAt, x.CreatedByName,
    };

    static async Task<object> DetailAsync(TorqdDb db, NcrRecord x)
    {
        var drawing = x.DrawingId is { } d ? await db.Drawings.AsNoTracking().Where(i => i.Id == d).Select(i => new { i.Id, i.DrawingNumber, i.Title }).FirstOrDefaultAsync() : null;
        var sourceWorkOrder = x.SourceWorkOrderId is { } wid
            ? await db.WorkOrders.AsNoTracking().Where(w => w.Id == wid).Select(w => new { w.Id, w.Number }).FirstOrDefaultAsync() : null;
        return new
        {
            x.Id, x.Number, x.PartId, x.PartNumber, x.PartDescription, x.DrawingId, drawing, x.QuantityAffected, x.Found, x.FoundByName, x.FoundOn,
            x.Repairable, x.Disposition, x.DispositionReason, x.DecidedByName, x.DecidedAt, x.Status,
            x.WorkOrderId, x.WorkOrderNumber, x.InspectionRequestId, x.SourceWorkOrderId, sourceWorkOrder, x.SourceType, x.SourceId,
            source = await NcrRaise.SourceAsync(db, x),
            x.CreatedAt, x.CreatedByName, x.UpdatedAt, x.UpdatedByName,
        };
    }
}
