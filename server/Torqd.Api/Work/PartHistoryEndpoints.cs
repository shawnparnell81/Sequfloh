using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Services;

namespace Torqd.Api.Work;

/// <summary>Past NCRs, inspections and FAI results for one part, newest first. Each list is null when the person can't view that kind of record.</summary>
public static class PartHistoryEndpoints
{
    public const int Recent = 10;

    public static void MapPartHistory(this WebApplication app)
    {
        app.MapGet("/api/parts/{id:guid}/history", async (Guid id, TorqdDb db, CurrentUser current) =>
        {
            if (!await db.Parts.AnyAsync(p => p.Id == id)) return Results.NotFound();
            var perms = await current.PermissionsAsync();

            object? ncrs = null, inspections = null, fai = null;
            int ncrTotal = 0, inspectionTotal = 0, faiTotal = 0;
            if (perms.Contains(Permissions.NcrView))
            {
                var q = db.NcrRecords.AsNoTracking().Where(x => x.PartId == id);
                ncrTotal = await q.CountAsync();
                ncrs = await q.OrderByDescending(x => x.CreatedAt).Take(Recent)
                    .Select(x => new { x.Id, x.Number, x.Found, x.Repairable, x.Disposition, x.Status, x.WorkOrderNumber, x.CreatedAt }).ToListAsync();
            }
            if (perms.Contains(Permissions.InspView))
            {
                var q = db.InspectionRequests.AsNoTracking().Where(x => x.PartId == id);
                inspectionTotal = await q.CountAsync();
                inspections = await q.OrderByDescending(x => x.CreatedAt).Take(Recent)
                    .Select(x => new { x.Id, x.Number, x.Status, x.InspectionType, x.InspectionResult, defectsFound = InspectionEndpoints.IsAql(x.InspectionType) ? x.DefectsFound : null, x.Reason, x.CreatedAt }).ToListAsync();
            }
            if (perms.Contains(Permissions.WoView))
            {
                var q = db.WorkOrders.AsNoTracking().Where(x => x.PartId == id && x.FaiResult != null);
                faiTotal = await q.CountAsync();
                fai = await q.OrderByDescending(x => x.FaiResultAt).Take(Recent)
                    .Select(x => new { x.Id, x.Number, x.Status, x.FaiResult, x.FaiDisposition, x.FaiResultNote, x.FaiResultAt }).ToListAsync();
            }
            return Results.Ok(new { ncrs, ncrTotal, inspections, inspectionTotal, fai, faiTotal });
        }).RequireAny(Permissions.WoView, Permissions.EngView, Permissions.NcrView, Permissions.InspView);
    }
}
