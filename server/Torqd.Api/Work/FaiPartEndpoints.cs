using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Torqd.Api.Work;

public record FaiPartCreate(string? PartNumber, string? ProductLine, DateOnly? EstimatedArrival, DateOnly? FaiDueDate, string? Status);
public record FaiPartUpdate(string? Status, DateOnly? FaiDueDate);

/// <summary>The FAI parts list on the FAI tab. Anyone who can open that tab can add, import and edit rows.</summary>
public static class FaiPartEndpoints
{
    const long MaxBytes = 20L * 1024 * 1024;

    public static void MapFaiParts(this WebApplication app)
    {
        var g = app.MapGroup("/api/fai/parts");

        g.MapGet("", async (TorqdDb db) =>
        {
            var rows = await db.FaiParts.AsNoTracking().Where(p => p.Status != FaiPartStatus.Completed)
                .OrderBy(p => p.CreatedAt).ThenBy(p => p.PartNumber).ToListAsync();
            var ids = rows.Where(p => p.WorkOrderId != null).Select(p => p.WorkOrderId!.Value).Distinct().ToList();
            var numbers = await db.WorkOrders.AsNoTracking().Where(w => ids.Contains(w.Id)).ToDictionaryAsync(w => w.Id, w => w.Number);
            return Results.Ok(rows.Select(p => new
            {
                p.Id, p.PartNumber, p.ProductLine, p.EstimatedArrival, p.FaiDueDate, p.Status, p.WorkOrderId,
                workOrderNumber = p.WorkOrderId is { } id && numbers.TryGetValue(id, out var n) ? n : null,
            }));
        }).RequireAny(Permissions.WoView);

        g.MapPost("", async (FaiPartCreate req, TorqdDb db) =>
        {
            if (Checked(req.PartNumber, req.ProductLine, req.Status) is { } err) return Validate.Problem(err);
            var now = DateTime.UtcNow;
            var row = new FaiPart
            {
                PartNumber = req.PartNumber!.Trim(),
                ProductLine = Blank(req.ProductLine),
                EstimatedArrival = req.EstimatedArrival,
                FaiDueDate = req.FaiDueDate,
                Status = req.Status!.Trim(),
                CreatedAt = now,
                UpdatedAt = now,
            };
            db.FaiParts.Add(row);
            await db.SaveChangesAsync();
            return Results.Created($"/api/fai/parts/{row.Id}", new { row.Id });
        }).RequireAny(Permissions.WoView);

        g.MapPut("/{id:guid}", async (Guid id, FaiPartUpdate req, TorqdDb db) =>
        {
            var row = await db.FaiParts.FirstOrDefaultAsync(p => p.Id == id);
            if (row is null) return Results.NotFound();
            var status = req.Status?.Trim() ?? "";
            if (!FaiPartStatus.All.Contains(status)) return Validate.Problem("Pick a status from the list.");
            row.Status = status;
            row.FaiDueDate = req.FaiDueDate;
            row.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { row.Id, row.Status, row.FaiDueDate });
        }).RequireAny(Permissions.WoView);

        g.MapPost("/import", async (HttpRequest request, TorqdDb db, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) return Validate.Problem("Send the file as a form upload.");
            var form = await request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file");
            if (file is null) return Validate.Problem("Choose a file.");
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (ext != ".xlsx") return Validate.Problem($"File type not accepted here ({(ext.Length == 0 ? "no extension" : ext)}).");
            if (file.Length == 0) return Validate.Problem("The file is empty.");
            if (file.Length > MaxBytes) return Validate.Problem("Larger than 20 MB.");
            await using var stream = file.OpenReadStream();
            var (rows, error) = FaiPartList.Read(stream);
            if (error is not null) return Validate.Problem(error);
            var result = await FaiPartList.ApplyAsync(db, FaiPartList.Collapse(rows!), ct);
            return Results.Ok(new { added = result.Added, updated = result.Updated, skipped = result.Skipped });
        }).RequireAny(Permissions.WoView).ImportsOn();
    }

    static string? Checked(string? partNumber, string? productLine, string? status)
    {
        if (Validate.Required(partNumber, "Part number", 200) is { } err) return err;
        if ((productLine?.Trim().Length ?? 0) > 300) return "Product line is too long.";
        if (status is null || !FaiPartStatus.All.Contains(status.Trim())) return "Pick a status from the list.";
        return null;
    }

    static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
