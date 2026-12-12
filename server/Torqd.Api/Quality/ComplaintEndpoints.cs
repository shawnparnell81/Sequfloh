using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;
using Torqd.Api.Work;
using static Torqd.Api.Quality.QmsRules;

namespace Torqd.Api.Quality;

public record ComplaintSave(string? Number, string? Title, Guid? CustomerId, string? CustomerName, string? CustomerReference, string? Category,
    string? Severity, bool? SafetyRelated, bool? RegulatoryReportable, string? RegulatoryNotes, Guid? PartId, string? PartNumber,
    string? LotOrDateCode, int? QuantityAffected, decimal? ClaimAmount, string? VehicleInfo, string? Description, string? Containment,
    string? RootCause, string? Response, DateOnly? ReceivedOn, DateOnly? ResponseDue, Guid? NcrId, Guid? CapaId);
public record StatusMove(string Status, string? Reason);

/// <summary>Customer complaints and warranty claims. Numbers are CC-year-xxxx.</summary>
public static class ComplaintEndpoints
{
    public static void MapComplaints(this WebApplication app)
    {
        var g = app.MapGroup("/api/complaints");

        g.MapGet("", async (string? status, string? q, TorqdDb db) =>
        {
            var rows = db.Complaints.AsNoTracking().AsQueryable();
            if (status == "open") rows = rows.Where(x => x.Status != "Closed" && x.Status != "Rejected");
            else if (status == "overdue") { var today = DateOnly.FromDateTime(DateTime.UtcNow); rows = rows.Where(x => (x.Status == "Received" || x.Status == "Investigating") && x.ResponseDue < today); }
            else if (!string.IsNullOrWhiteSpace(status)) rows = rows.Where(x => x.Status == status);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{SystemEndpoints.EscapeLike(q.Trim())}%";
                rows = rows.Where(x => EF.Functions.ILike(x.Number, like, "\\") || EF.Functions.ILike(x.Title, like, "\\") || EF.Functions.ILike(x.PartNumber ?? "", like, "\\") || EF.Functions.ILike(x.CustomerName ?? "", like, "\\") || EF.Functions.ILike(x.CustomerReference ?? "", like, "\\"));
            }
            return Results.Ok(await rows.OrderByDescending(x => x.ReceivedOn).ThenByDescending(x => x.CreatedAt).Take(1000).ToListAsync());
        }).RequireAny(Permissions.ComplaintsView);

        g.MapGet("/options", () => Results.Ok(new { categories = ComplaintCategories, severities = Severities, moves = ComplaintMoves }))
            .RequireAny(Permissions.ComplaintsView);

        g.MapGet("/{id:guid}", async (Guid id, TorqdDb db) =>
        {
            var c = await db.Complaints.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            var ncr = c.NcrId is { } n ? await db.NcrRecords.AsNoTracking().Where(x => x.Id == n).Select(x => new { x.Id, x.Number, x.Status }).FirstOrDefaultAsync() : null;
            var capa = c.CapaId is { } cc ? await db.CapaRecords.AsNoTracking().Where(x => x.Id == cc).Select(x => new { x.Id, x.Number, x.Status }).FirstOrDefaultAsync() : null;
            return Results.Ok(new { complaint = c, ncr, capa, next = ComplaintMoves.GetValueOrDefault(c.Status) ?? [] });
        }).RequireAny(Permissions.ComplaintsView);

        g.MapPost("/{id:guid}/ncr", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var c = await db.Complaints.FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            if (c.NcrId is not null) return Validate.Problem("An NCR is already open for this complaint.", 409);
            var me = (await current.GetAsync())!;
            var (partId, number, description) = await NcrRaise.PartAsync(db, c.PartId, c.PartNumber, null);
            var draft = new NcrRaise.Draft(
                partId, number, description, await NcrRaise.DrawingAsync(db, null, partId),
                c.QuantityAffected, NcrRaise.JoinFound([c.Description]), NcrRaise.Who(null, me.DisplayName),
                c.ReceivedOn, null, null);
            return await NcrRaise.Open(db, current, audit, NcrRaise.Complaint, c.Id, draft, "An NCR is already open for this complaint.",
                async ncr => { c.NcrId = ncr.Id; await Task.CompletedTask; });
        }).RequireAny(Permissions.NcrCreate);

        g.MapPost("", async (ComplaintSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var me = (await current.GetAsync())!;
            var c = new ComplaintRecord { CreatedById = me.Id, CreatedByName = me.DisplayName, UpdatedByName = me.DisplayName, ReceivedOn = DateOnly.FromDateTime(DateTime.UtcNow) };
            if (await ApplyAsync(db, c, req) is { } err) return Validate.Problem(err);
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync("LOCK TABLE complaint_records IN SHARE ROW EXCLUSIVE MODE");
            if (string.IsNullOrWhiteSpace(req.Number)) c.Number = NextNumber("CC", LocalYear(), await db.Complaints.Select(x => x.NumberKey).ToListAsync());
            c.NumberKey = c.Number.ToUpperInvariant();
            if (await db.Complaints.AnyAsync(x => x.NumberKey == c.NumberKey)) return Validate.Problem("That complaint number is already used.", 409);
            db.Complaints.Add(c);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await audit.RecordAsync("create", "complaint", c.Id.ToString(), $"Logged {c.Number}");
            return Results.Created($"/api/complaints/{c.Id}", new { id = c.Id, number = c.Number });
        }).RequireAny(Permissions.ComplaintsEdit);

        g.MapPut("/{id:guid}", async (Guid id, ComplaintSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var c = await db.Complaints.FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            if (c.Status is "Closed" or "Rejected") return Validate.Problem($"A {c.Status.ToLowerInvariant()} complaint can't be edited. Reopen it first.", 409);
            if (await ApplyAsync(db, c, req) is { } err) return Validate.Problem(err);
            var key = c.Number.ToUpperInvariant();
            if (key != c.NumberKey && await db.Complaints.AnyAsync(x => x.NumberKey == key && x.Id != id)) return Validate.Problem("That complaint number is already used.", 409);
            c.NumberKey = key;
            c.UpdatedAt = DateTime.UtcNow; c.UpdatedByName = (await current.GetAsync())!.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "complaint", c.Id.ToString(), $"Edited {c.Number}");
            return Results.Ok(new { id = c.Id });
        }).RequireAny(Permissions.ComplaintsEdit);

        g.MapPost("/{id:guid}/status", async (Guid id, StatusMove req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var c = await db.Complaints.FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            var perms = await current.PermissionsAsync();
            if (req.Status is "Closed" or "Rejected" || c.Status is "Closed" or "Rejected")
                if (!perms.Contains(Permissions.ComplaintsClose)) return Validate.Problem("Closing, rejecting or reopening needs the Close complaints permission.", 403);
            if (req.Status == "Rejected" && string.IsNullOrWhiteSpace(req.Reason)) return Validate.Problem("Type why the complaint isn't valid.");
            var capa = c.CapaId is { } cid ? await db.CapaRecords.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cid) : null;
            if (ComplaintBlock(c, req.Status, capa) is { } why) return Validate.Problem(why, 409);
            var from = c.Status;
            c.Status = req.Status;
            if (req.Status == "Responded") c.RespondedOn ??= DateOnly.FromDateTime(DateTime.UtcNow);
            c.ClosedAt = req.Status is "Closed" or "Rejected" ? DateTime.UtcNow : null;
            c.UpdatedAt = DateTime.UtcNow; c.UpdatedByName = (await current.GetAsync())!.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("status", "complaint", c.Id.ToString(), $"{c.Number}: {from} → {c.Status}{(string.IsNullOrWhiteSpace(req.Reason) ? "" : $" ({req.Reason.Trim()})")}");
            return Results.Ok(new { status = c.Status });
        }).RequireAny(Permissions.ComplaintsEdit, Permissions.ComplaintsClose);

        // Opens a CAPA from the complaint and links it both ways.
        g.MapPost("/{id:guid}/capa", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var c = await db.Complaints.FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            if (c.CapaId is not null) return Validate.Problem("This complaint already has a CAPA.", 409);
            var me = (await current.GetAsync())!;
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync("LOCK TABLE capa_records IN SHARE ROW EXCLUSIVE MODE");
            var number = NextNumber("CAPA", LocalYear(), await db.CapaRecords.Select(x => x.NumberKey).ToListAsync());
            var capa = new CapaRecord
            {
                Number = number, NumberKey = number, Title = c.Title, Source = "Complaint", Severity = c.Severity, ComplaintId = c.Id, NcrId = c.NcrId,
                PartId = c.PartId, PartNumber = c.PartNumber, Problem = c.Description, Containment = c.Containment,
                CreatedById = me.Id, CreatedByName = me.DisplayName, UpdatedByName = me.DisplayName,
            };
            db.CapaRecords.Add(capa);
            c.CapaId = capa.Id;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await audit.RecordAsync("create", "capa", capa.Id.ToString(), $"Opened {capa.Number} from {c.Number}");
            return Results.Ok(new { id = capa.Id, number = capa.Number });
        }).RequireAny(Permissions.CapaEdit);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var c = await db.Complaints.FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            db.Complaints.Remove(c);
            await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "complaint", id.ToString(), $"Deleted {c.Number}");
            return Results.NoContent();
        }).RequireAny(Permissions.ComplaintsDelete);
    }

    static async Task<string?> ApplyAsync(TorqdDb db, ComplaintRecord c, ComplaintSave s)
    {
        if ((Pick(s.Category, ComplaintCategories, "Category") ?? Pick(s.Severity, Severities, "Severity")) is { } bad) return bad;
        if (!string.IsNullOrWhiteSpace(s.Number)) c.Number = s.Number.Trim();
        if (c.Number.Length > 20) return "The number can be up to 20 characters.";
        if (s.Title is not null) c.Title = s.Title.Trim();
        if (string.IsNullOrWhiteSpace(c.Title)) return "Type a title.";
        if (c.Title.Length > 300) return "The title can be up to 300 characters.";
        if (s.CustomerId is { } cid)
        {
            var cust = await db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cid);
            if (cust is null) return "That customer isn't on the customer list.";
            c.CustomerId = cid; c.CustomerName = cust.Name;
        }
        else { c.CustomerId = null; c.CustomerName = Clean(s.CustomerName); }
        if (c.CustomerName is null) return "Pick or type the customer.";
        c.CustomerReference = Clean(s.CustomerReference);
        if (s.Category is not null) c.Category = s.Category;
        if (s.Severity is not null) c.Severity = s.Severity;
        if (s.SafetyRelated is { } sr) c.SafetyRelated = sr;
        if (s.RegulatoryReportable is { } rr) c.RegulatoryReportable = rr;
        c.RegulatoryNotes = Clean(s.RegulatoryNotes);
        if (s.PartId is { } pid)
        {
            var p = await db.Parts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == pid);
            if (p is null) return "That part isn't in the Part Master.";
            c.PartId = pid; c.PartNumber = Clean(s.PartNumber) ?? p.PartNumber;
        }
        else { c.PartId = null; c.PartNumber = Clean(s.PartNumber); }
        if (s.QuantityAffected is < 0) return "Quantity can't be negative.";
        if (s.ClaimAmount is < 0) return "The claim amount can't be negative.";
        c.LotOrDateCode = Clean(s.LotOrDateCode); c.QuantityAffected = s.QuantityAffected; c.ClaimAmount = s.ClaimAmount;
        c.VehicleInfo = Clean(s.VehicleInfo); c.Description = Clean(s.Description); c.Containment = Clean(s.Containment);
        c.RootCause = Clean(s.RootCause); c.Response = Clean(s.Response);
        if (s.ReceivedOn is { } r) { if (c.ReceivedOn != r) c.ResponseDue = null; c.ReceivedOn = r; }
        if (s.ResponseDue is not null) c.ResponseDue = s.ResponseDue;
        if (s.NcrId is { } nid && !await db.NcrRecords.AnyAsync(x => x.Id == nid)) return "That NCR doesn't exist.";
        if (s.CapaId is { } kid && !await db.CapaRecords.AnyAsync(x => x.Id == kid)) return "That CAPA doesn't exist.";
        c.NcrId = s.NcrId; c.CapaId = s.CapaId;
        NormalizeComplaint(c);
        return null;
    }
}
