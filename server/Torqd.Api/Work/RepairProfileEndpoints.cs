using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;

namespace Torqd.Api.Work;

public record RepairPartLine(string PartNumber, string? Description, decimal Quantity, string? Notes);
public record RepairProfileSave(Guid? WorkInstructionId, Guid? DrawingId, List<RepairPartLine>? Parts);

/// <summary>An optional repair profile on a part. Existing repair orders are not changed by saving one.</summary>
public static class RepairProfileEndpoints
{
    static readonly string[] FaiTypes = ["FAI", "Validation / FAI"];

    public static void MapRepairProfiles(this WebApplication app)
    {
        var g = app.MapGroup("/api/repair/profiles");

        g.MapGet("/{partId:guid}", async (Guid partId, TorqdDb db) =>
        {
            var part = await db.Parts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == partId);
            if (part is null) return Results.NotFound();
            var line = await db.ProductLines.AsNoTracking().Where(l => l.Id == part.ProductLineId).Select(l => new { l.Id, l.Name }).FirstAsync();
            var linked = await db.PartDrawingLinks.AsNoTracking().Where(x => x.PartId == partId).Select(x => x.DrawingId).ToListAsync();
            var drawings = await db.Drawings.AsNoTracking().Where(d => linked.Contains(d.Id)).OrderBy(d => d.NumberKey)
                .Select(d => new { d.Id, d.DrawingNumber, d.Title }).ToListAsync();
            var profile = await db.RepairProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.PartId == partId);
            var parts = profile is null ? [] : await db.RepairProfileParts.AsNoTracking().Where(p => p.ProfileId == profile.Id).OrderBy(p => p.Seq)
                .Select(p => new { p.Id, p.PartNumber, p.Description, p.Quantity, p.Notes }).ToListAsync();
            object? wi = null;
            if (profile?.WorkInstructionId is { } wid)
                wi = await db.WorkInstructions.AsNoTracking().Where(w => w.Id == wid).Select(w => new { w.Id, w.Number, w.Title, w.InstructionType }).FirstOrDefaultAsync();
            return Results.Ok(new
            {
                part = new { part.Id, part.PartNumber, part.Description, productLineId = line.Id, lineName = line.Name },
                drawings,
                profile = profile is null ? null : new { profile.Id, profile.WorkInstructionId, profile.DrawingId, profile.UpdatedAt, profile.UpdatedByName, workInstruction = wi, parts },
            });
        }).RequireAny(Permissions.WoView);

        g.MapPut("/{partId:guid}", async (Guid partId, RepairProfileSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            if (!await db.Parts.AnyAsync(p => p.Id == partId)) return Results.NotFound();
            if (req.WorkInstructionId is { } wid)
            {
                var releasedOnly = await MoreSettings.OnAsync(db, "releasedInstructionsOnly");
                var wi = await db.WorkInstructions.AsNoTracking().FirstOrDefaultAsync(w => w.Id == wid && (releasedOnly ? w.Status == WiStatus.Released : w.Status != WiStatus.Archived));
                if (wi is null) return Validate.Problem("That work instruction isn't available.");
                if (wi.InstructionType is { } t && FaiTypes.Contains(t)) return Validate.Problem("A repair profile uses a repair work instruction, not an FAI instruction.");
            }
            if (req.DrawingId is { } did)
            {
                if (!await db.PartDrawingLinks.AnyAsync(x => x.PartId == partId && x.DrawingId == did))
                    return Validate.Problem("Pick a drawing that is already linked to this part.");
            }
            var lines = req.Parts ?? [];
            if (lines.Count > 200) return Validate.Problem("Keep the parts list to 200 lines.");
            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line.PartNumber) || line.PartNumber.Trim().Length > 100) return Validate.Problem("Each replacement part needs a part number.");
                if (line.Quantity < 0 || line.Quantity > 1_000_000) return Validate.Problem("Quantity must be zero or more.");
                if ((line.Description?.Length ?? 0) > 500 || (line.Notes?.Length ?? 0) > 1000) return Validate.Problem("A parts line is too long.");
            }
            var me = (await current.GetAsync())!;
            var profile = await db.RepairProfiles.FirstOrDefaultAsync(p => p.PartId == partId);
            if (profile is null) db.RepairProfiles.Add(profile = new RepairProfile { PartId = partId });
            profile.WorkInstructionId = req.WorkInstructionId;
            profile.DrawingId = req.DrawingId;
            profile.UpdatedAt = DateTime.UtcNow;
            profile.UpdatedByName = me.DisplayName;
            var old = await db.RepairProfileParts.Where(p => p.ProfileId == profile.Id).ToListAsync();
            db.RepairProfileParts.RemoveRange(old);
            for (var i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                db.RepairProfileParts.Add(new RepairProfilePart
                {
                    ProfileId = profile.Id, Seq = i + 1, PartNumber = line.PartNumber.Trim(),
                    Description = string.IsNullOrWhiteSpace(line.Description) ? null : line.Description.Trim(),
                    Quantity = line.Quantity, Notes = string.IsNullOrWhiteSpace(line.Notes) ? null : line.Notes.Trim(),
                });
            }
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "repair-profile", profile.Id.ToString(), $"Saved the repair profile for part {partId}");
            return Results.Ok(new { id = profile.Id });
        }).RequireAny(Permissions.WoEdit);

        g.MapDelete("/{partId:guid}", async (Guid partId, TorqdDb db, AuditTrail audit) =>
        {
            var profile = await db.RepairProfiles.FirstOrDefaultAsync(p => p.PartId == partId);
            if (profile is null) return Results.NoContent();
            db.RepairProfiles.Remove(profile);
            await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "repair-profile", profile.Id.ToString(), "Removed the repair profile");
            return Results.NoContent();
        }).RequireAny(Permissions.WoEdit);
    }
}
