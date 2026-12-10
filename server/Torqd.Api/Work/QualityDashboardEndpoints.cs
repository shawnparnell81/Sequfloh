using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Services;

namespace Torqd.Api.Work;

/// <summary>Quality at a glance from existing NCRs, inspections and work orders. Each section is null when the person can't view that kind of record.</summary>
public static class QualityDashboardEndpoints
{
    public static readonly int[] Periods = [30, 90, 365];
    public const int TopParts = 10;

    public static void MapQualityDashboard(this WebApplication app)
    {
        app.MapGet("/api/quality/dashboard", async (int? days, string? today, DateTime? from, TorqdDb db, CurrentUser current) =>
        {
            var period = days is { } d && Periods.Contains(d) ? d : Periods[0];
            var day = DateOnly.TryParseExact(today, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : DateOnly.FromDateTime(DateTime.UtcNow);
            var first = day.AddDays(1 - period);
            var since = from?.ToUniversalTime() ?? DateTime.SpecifyKind(first.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            var perms = await current.PermissionsAsync();

            object? ncr = null, inspections = null, workOrders = null;
            if (perms.Contains(Permissions.NcrView))
            {
                var all = db.NcrRecords.AsNoTracking();
                var recent = all.Where(x => x.CreatedAt >= since);
                var byPart = await recent.GroupBy(x => x.PartNumber)
                    .Select(g => new { partNumber = g.Key, count = g.Count(), quantity = g.Sum(x => x.QuantityAffected ?? 0) })
                    .ToListAsync();
                var top = byPart.OrderByDescending(x => x.count).ThenBy(x => x.partNumber ?? "").Take(TopParts).ToList();
                ncr = new
                {
                    open = await all.CountAsync(x => x.Status == "Open"),
                    needsDecision = await all.CountAsync(x => x.Repairable == null || x.Repairable == "Not sure"),
                    opened = byPart.Sum(x => x.count),
                    quantity = byPart.Sum(x => x.quantity),
                    byPart = top,
                    otherCount = byPart.Sum(x => x.count) - top.Sum(x => x.count),
                    dispositions = await recent.Where(x => x.Repairable != null && x.Repairable != "Not sure")
                        .GroupBy(x => x.Disposition ?? x.Repairable)
                        .Select(g => new { name = g.Key, count = g.Count() })
                        .OrderByDescending(x => x.count).ToListAsync(),
                };
            }
            if (perms.Contains(Permissions.InspView))
            {
                var all = db.InspectionRequests.AsNoTracking();
                var open = all.Where(x => x.Status == InspStatus.Open || x.Status == InspStatus.InProgress);
                var recent = all.Where(x => x.CreatedAt >= since && x.Status != InspStatus.Cancelled);
                inspections = new
                {
                    open = await open.CountAsync(),
                    overdue = await open.CountAsync(x => x.RequestedDate != null && x.RequestedDate < day),
                    requested = await recent.CountAsync(),
                    done = await recent.CountAsync(x => x.Status == InspStatus.Done),
                    results = await recent.Where(x => x.InspectionResult != null)
                        .GroupBy(x => x.InspectionResult)
                        .Select(g => new { name = g.Key, count = g.Count() })
                        .OrderByDescending(x => x.count).ToListAsync(),
                    critical = await recent.SumAsync(x => x.CriticalDefects ?? 0),
                    major = await recent.SumAsync(x => x.MajorDefects ?? 0),
                    minor = await recent.SumAsync(x => x.MinorDefects ?? 0),
                };
            }
            if (perms.Contains(Permissions.WoView))
            {
                var open = db.WorkOrders.AsNoTracking().Where(x => WoStatus.Open.Contains(x.Status));
                var fai = db.WorkOrders.AsNoTracking().Where(x => x.FaiResultAt >= since && x.FaiResult != null);
                workOrders = new
                {
                    open = await open.CountAsync(),
                    overdue = await open.CountAsync(x => x.DueDate != null && x.DueDate < day),
                    onHold = await open.CountAsync(x => x.Status == WoStatus.OnHold),
                    closed = await db.WorkOrders.CountAsync(x => x.Status == WoStatus.Closed && x.ClosedAt >= since),
                    faiReview = await db.WorkOrders.CountAsync(x => x.Status == WoStatus.FaiReview),
                    faiPass = await fai.CountAsync(x => x.FaiResult == "Pass"),
                    faiFail = await fai.CountAsync(x => x.FaiResult == "Fail"),
                };
            }
            return Results.Ok(new { days = period, since = first, today = day, ncr, inspections, workOrders });
        }).RequireAny(Permissions.NcrView, Permissions.InspView, Permissions.WoView);
    }
}
