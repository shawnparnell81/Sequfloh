using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;

namespace Torqd.Api.Erp;

public record SyncRequest(string? Kind, bool Full);

/// <summary>Admin &gt; NetSuite: connection status (never secrets), test connection, run a sync, the sync log, NetSuite
/// records and the write-back queue.</summary>
public static class NetSuiteEndpoints
{
    public static void MapNetSuite(this WebApplication app)
    {
        var g = app.MapGroup("/api/netsuite");

        g.MapGet("/status", async (IOptions<NetSuiteOptions> opt, TorqdDb db) =>
        {
            var o = opt.Value;
            var last = await db.ErpSyncRuns.AsNoTracking().OrderByDescending(r => r.StartedAt).Take(1).FirstOrDefaultAsync();
            return Results.Ok(new
            {
                configured = o.Configured,
                account = string.IsNullOrWhiteSpace(o.AccountId) ? null : o.AccountId.Trim().ToUpperInvariant(),
                sandbox = o.IsSandbox,
                missing = new[] { ("NetSuite__AccountId", o.AccountId), ("NetSuite__ClientId", o.ClientId), ("NetSuite__CertificateId", o.CertificateId), ("NetSuite__PrivateKeyPem", o.PrivateKeyPem) }
                    .Where(x => string.IsNullOrWhiteSpace(x.Item2)).Select(x => x.Item1),
                scope = o.Scope, syncEnabled = o.SyncEnabled, syncMinutes = o.SyncMinutes, writeBackEnabled = o.WriteBackEnabled,
                writeBackReady = !string.IsNullOrWhiteSpace(o.ScrapAccountId) && !string.IsNullOrWhiteSpace(o.LocationId),
                counts = await db.ErpRecords.GroupBy(r => r.Kind).Select(x => new { kind = x.Key, total = x.Count(), linked = x.Count(r => r.LinkedId != null) }).ToListAsync(),
                queued = await db.ErpOutbox.CountAsync(x => x.Status != "sent"),
                last,
            });
        }).RequireAny(Permissions.ErpView);

        g.MapPost("/test", async (NetSuiteClient ns, AuditTrail audit, CancellationToken ct) =>
        {
            try
            {
                var row = await ns.PingAsync(ct);
                await audit.RecordAsync("test", "netsuite", "connection", "Tested the NetSuite connection: ok");
                return Results.Ok(new { ok = true, subsidiary = row?["name"]?.ToString() });
            }
            catch (NetSuiteException e)
            {
                return Results.Ok(new { ok = false, code = e.Code, error = e.Message });
            }
        }).RequireAny(Permissions.ErpManage);

        g.MapPost("/sync", async (SyncRequest req, NetSuiteSync sync, IOptions<NetSuiteOptions> opt, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            if (!opt.Value.Configured) return Validate.Problem("NetSuite isn't connected yet. Set the NetSuite settings on the server first.", 409);
            var kinds = string.IsNullOrWhiteSpace(req.Kind) ? NetSuiteSync.Kinds : [req.Kind];
            if (kinds.Any(k => !NetSuiteSync.Kinds.Contains(k))) return Validate.Problem("Kind must be item, vendor, customer or rma.");
            var who = (await current.GetAsync())!.DisplayName;
            var runs = new List<ErpSyncRun>();
            foreach (var k in kinds) runs.Add(await sync.PullAsync(k, who, req.Full, ct));
            await audit.RecordAsync("sync", "netsuite", "pull", $"Pulled from NetSuite: {string.Join(", ", runs.Select(r => $"{r.Kind} {r.Outcome} ({r.Read})"))}");
            return Results.Ok(runs);
        }).RequireAny(Permissions.ErpManage);

        g.MapPost("/push", async (NetSuiteSync sync, CurrentUser current, CancellationToken ct) =>
            Results.Ok(await sync.PushAsync((await current.GetAsync())!.DisplayName, ct))).RequireAny(Permissions.ErpManage);

        g.MapGet("/runs", async (TorqdDb db) =>
            Results.Ok(await db.ErpSyncRuns.AsNoTracking().OrderByDescending(r => r.StartedAt).Take(100).ToListAsync())).RequireAny(Permissions.ErpView);

        g.MapGet("/records", async (string? kind, string? q, TorqdDb db) =>
        {
            var rows = db.ErpRecords.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(kind)) rows = rows.Where(r => r.Kind == kind);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{SystemEndpoints.EscapeLike(q.Trim())}%";
                rows = rows.Where(r => EF.Functions.ILike(r.Number, like, "\\") || EF.Functions.ILike(r.Name ?? "", like, "\\"));
            }
            return Results.Ok(await rows.OrderBy(r => r.Kind).ThenBy(r => r.NumberKey).Take(500)
                .Select(r => new { r.Id, r.Kind, r.ErpId, r.Number, r.Name, r.IsInactive, r.LinkedId, r.SyncedAt }).ToListAsync());
        }).RequireAny(Permissions.ErpView);

        g.MapGet("/outbox", async (TorqdDb db) =>
            Results.Ok(await db.ErpOutbox.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(200)
                .Select(x => new { x.Id, x.Kind, x.ExternalId, x.RecordType, x.Status, x.Attempts, x.LastError, x.ErpId, x.CreatedAt, x.CreatedByName, x.SentAt }).ToListAsync()))
            .RequireAny(Permissions.ErpView);

        // Queue an MRB scrap disposition for NetSuite. Needs the part to be matched to a NetSuite item.
        app.MapPost("/api/ncr/{id:guid}/mrb/{did:guid}/netsuite", async (Guid id, Guid did, TorqdDb db, NetSuiteSync sync, IOptions<NetSuiteOptions> opt, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            var d = await db.MrbDispositions.FirstOrDefaultAsync(x => x.Id == did && x.NcrId == id, ct);
            if (d is null) return Results.NotFound();
            if (d.Disposition != "Scrap") return Validate.Problem("Only scrap dispositions are sent to NetSuite as inventory adjustments. Others are handled in NetSuite as usual.", 409);
            var o = opt.Value;
            if (string.IsNullOrWhiteSpace(o.ScrapAccountId) || string.IsNullOrWhiteSpace(o.LocationId)) return Validate.Problem("Set NetSuite__ScrapAccountId and NetSuite__LocationId on the server first.", 409);
            var ncr = await db.NcrRecords.AsNoTracking().FirstAsync(n => n.Id == id, ct);
            var item = ncr.PartId is { } pid ? await db.ErpRecords.AsNoTracking().FirstOrDefaultAsync(r => r.Kind == "item" && r.LinkedId == pid, ct) : null;
            if (item is null) return Validate.Problem("This NCR's part isn't matched to a NetSuite item yet. Pull items from NetSuite first.", 409);
            var who = (await current.GetAsync())!.DisplayName;
            var queued = await sync.QueueMrbAsync(d, item.ErpId, who, ct);
            await audit.RecordAsync("edit", "ncr", id.ToString(), $"Queued MRB scrap × {d.Quantity} for NetSuite ({queued.ExternalId})");
            return Results.Ok(new { queued.Id, queued.ExternalId, queued.Status });
        }).RequireAny(Permissions.ErpManage);
    }
}
