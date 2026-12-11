using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;
using static Torqd.Api.Quality.QmsRules;

namespace Torqd.Api.Quality;

public record MrbSave(string Disposition, int Quantity, string Justification, string? CustomerApprovalReference, string? Members);
public record MrbApproval(string Reference);
public record NcrClose(string? Note);

/// <summary>MRB dispositions on an NCR, and closing an NCR once every affected piece has one.</summary>
public static class MrbEndpoints
{
    public static void MapMrb(this WebApplication app)
    {
        var g = app.MapGroup("/api/ncr/{id:guid}");

        g.MapGet("/mrb", async (Guid id, TorqdDb db) =>
        {
            if (!await db.NcrRecords.AnyAsync(x => x.Id == id)) return Results.NotFound();
            var rows = await db.MrbDispositions.AsNoTracking().Where(x => x.NcrId == id).OrderBy(x => x.CreatedAt).ToListAsync();
            var capas = await db.CapaRecords.AsNoTracking().Where(x => x.NcrId == id).Select(x => new { x.Id, x.Number, x.Status }).ToListAsync();
            var scars = await db.Scars.AsNoTracking().Where(x => x.NcrId == id).Select(x => new { x.Id, x.Number, x.Status }).ToListAsync();
            return Results.Ok(new { dispositions = rows, options = Dispositions, capas, scars });
        }).RequireAny(Permissions.NcrView);

        g.MapPost("/mrb", async (Guid id, MrbSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var ncr = await db.NcrRecords.FirstOrDefaultAsync(x => x.Id == id);
            if (ncr is null) return Results.NotFound();
            if (ncr.Status == "Closed") return Validate.Problem("Reopen the NCR to add a disposition.", 409);
            if (!Dispositions.Contains(req.Disposition)) return Validate.Problem($"Disposition must be one of: {string.Join(", ", Dispositions)}.");
            if (req.Quantity <= 0) return Validate.Problem("Quantity must be more than 0.");
            if (string.IsNullOrWhiteSpace(req.Justification)) return Validate.Problem("Type the justification.");
            var already = await db.MrbDispositions.Where(x => x.NcrId == id).SumAsync(x => (int?)x.Quantity) ?? 0;
            if (ncr.QuantityAffected is { } qa && already + req.Quantity > qa)
                return Validate.Problem($"That would disposition {already + req.Quantity} pieces, but only {qa} are affected.");
            var me = (await current.GetAsync())!;
            var d = new MrbDisposition
            {
                NcrId = id, Disposition = req.Disposition, Quantity = req.Quantity, Justification = req.Justification.Trim(),
                CustomerApprovalRequired = NeedsCustomerApproval(req.Disposition), CustomerApprovalReference = Clean(req.CustomerApprovalReference),
                Members = Clean(req.Members), CreatedByName = me.DisplayName,
            };
            db.MrbDispositions.Add(d);
            ncr.UpdatedAt = DateTime.UtcNow; ncr.UpdatedByName = me.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "ncr", id.ToString(), $"{ncr.Number}: MRB {d.Disposition} × {d.Quantity}");
            return Results.Ok(new { id = d.Id, d.CustomerApprovalRequired });
        }).RequireAny(Permissions.NcrMrb);

        g.MapPost("/mrb/{did:guid}/approval", async (Guid id, Guid did, MrbApproval req, TorqdDb db, AuditTrail audit) =>
        {
            var d = await db.MrbDispositions.FirstOrDefaultAsync(x => x.Id == did && x.NcrId == id);
            if (d is null) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(req.Reference)) return Validate.Problem("Type the customer's approval reference.");
            d.CustomerApprovalReference = req.Reference.Trim();
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "ncr", id.ToString(), $"MRB customer approval {d.CustomerApprovalReference}");
            return Results.Ok(new { id = d.Id });
        }).RequireAny(Permissions.NcrMrb);

        g.MapDelete("/mrb/{did:guid}", async (Guid id, Guid did, TorqdDb db, AuditTrail audit) =>
        {
            var d = await db.MrbDispositions.FirstOrDefaultAsync(x => x.Id == did && x.NcrId == id);
            if (d is null) return Results.NotFound();
            if (d.ErpReference is not null) return Validate.Problem("This disposition was already sent to NetSuite and can't be deleted.", 409);
            if (await db.NcrRecords.AnyAsync(x => x.Id == id && x.Status == "Closed")) return Validate.Problem("Reopen the NCR first.", 409);
            db.MrbDispositions.Remove(d);
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "ncr", id.ToString(), $"Removed MRB {d.Disposition} × {d.Quantity}");
            return Results.NoContent();
        }).RequireAny(Permissions.NcrMrb);

        g.MapPost("/close", async (Guid id, NcrClose req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var ncr = await db.NcrRecords.FirstOrDefaultAsync(x => x.Id == id);
            if (ncr is null) return Results.NotFound();
            if (ncr.Status == "Closed") return Validate.Problem("This NCR is already closed.", 409);
            var rows = await db.MrbDispositions.Where(x => x.NcrId == id).ToListAsync();
            if (rows.Count == 0 && ncr.Repairable is null) return Validate.Problem("Answer the repair decision or record an MRB disposition first.", 409);
            if (MrbCloseBlock(ncr.QuantityAffected, rows) is { } why) return Validate.Problem(why, 409);
            var me = (await current.GetAsync())!;
            ncr.Status = "Closed"; ncr.UpdatedAt = DateTime.UtcNow; ncr.UpdatedByName = me.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("status", "ncr", id.ToString(), $"Closed {ncr.Number}{(string.IsNullOrWhiteSpace(req.Note) ? "" : $" ({req.Note.Trim()})")}");
            return Results.Ok(new { status = ncr.Status });
        }).RequireAny(Permissions.NcrDecide);

        g.MapPost("/reopen", async (Guid id, NcrClose req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var ncr = await db.NcrRecords.FirstOrDefaultAsync(x => x.Id == id);
            if (ncr is null) return Results.NotFound();
            if (ncr.Status != "Closed") return Validate.Problem("Only a closed NCR can be reopened.", 409);
            if (string.IsNullOrWhiteSpace(req.Note)) return Validate.Problem("Type why the NCR is reopened.");
            ncr.Status = ncr.Repairable is null or "Not sure" ? "Open" : "Decided";
            ncr.UpdatedAt = DateTime.UtcNow; ncr.UpdatedByName = (await current.GetAsync())!.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("status", "ncr", id.ToString(), $"Reopened {ncr.Number} ({req.Note.Trim()})");
            return Results.Ok(new { status = ncr.Status });
        }).RequireAny(Permissions.NcrDecide);

        // Opens a CAPA from the NCR and links it.
        g.MapPost("/capa", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var ncr = await db.NcrRecords.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (ncr is null) return Results.NotFound();
            var me = (await current.GetAsync())!;
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync("LOCK TABLE capa_records IN SHARE ROW EXCLUSIVE MODE");
            var number = NextNumber("CAPA", LocalYear(), await db.CapaRecords.Select(x => x.NumberKey).ToListAsync());
            var capa = new CapaRecord
            {
                Number = number, NumberKey = number, Title = $"{ncr.Number}{(ncr.PartNumber is null ? "" : $" {ncr.PartNumber}")}", Source = "NCR", NcrId = id,
                PartId = ncr.PartId, PartNumber = ncr.PartNumber, Problem = ncr.Found,
                CreatedById = me.Id, CreatedByName = me.DisplayName, UpdatedByName = me.DisplayName,
            };
            db.CapaRecords.Add(capa);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await audit.RecordAsync("create", "capa", capa.Id.ToString(), $"Opened {capa.Number} from {ncr.Number}");
            return Results.Ok(new { id = capa.Id, number = capa.Number });
        }).RequireAny(Permissions.CapaEdit);
    }
}
