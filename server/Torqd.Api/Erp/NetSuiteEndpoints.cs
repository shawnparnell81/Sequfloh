using System.Text;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;

namespace Torqd.Api.Erp;

/// <summary>Admin &gt; NetSuite: connection profiles, a test, and the sync log. Calls wait until Enabled is ticked.</summary>
public static class NetSuiteEndpoints
{

    public static void MapNetSuite(this WebApplication app)
    {
        var g = app.MapGroup("/api/netsuite");

        g.MapGet("/settings", async (NetSuiteSettingsStore store, CancellationToken ct) =>
        {
            try { return Results.Ok(await store.PublicAsync(ct)); }
            catch (NetSuiteException e) { return Validate.Problem(e.Message, 409); }
        }).RequireAny(Permissions.SettingsManage, Permissions.RolesManage);

        g.MapPut("/settings", async (NetSuiteSaveRequest req, NetSuiteSettingsStore store, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            try
            {
                var who = (await current.GetAsync())!.DisplayName;
                await store.SaveAsync(req.Profile, who, ct);
                await audit.RecordAsync("edit", "netsuite", req.Profile.Profile, $"Saved the NetSuite {req.Profile.Profile} connection.");
                return Results.Ok(await store.PublicAsync(ct));
            }
            catch (NetSuiteException e) { return Validate.Problem(e.Message); }
        }).RequireAny(Permissions.SettingsManage, Permissions.RolesManage);

        g.MapPut("/active", async (NetSuiteActiveRequest req, NetSuiteSettingsStore store, AuditTrail audit, CancellationToken ct) =>
        {
            try
            {
                await store.SetActiveAsync(req.Profile, ct);
                await audit.RecordAsync("edit", "netsuite", req.Profile, $"Set the active NetSuite connection to {req.Profile}.");
                return Results.Ok(await store.PublicAsync(ct));
            }
            catch (NetSuiteException e) { return Validate.Problem(e.Message); }
        }).RequireAny(Permissions.SettingsManage, Permissions.RolesManage);

        g.MapGet("/status", async (NetSuiteSettingsStore store, TorqdDb db, CancellationToken ct) =>
        {
            var o = await store.ResolveAsync(null, ct);
            var counts = await db.ErpRecords.GroupBy(r => r.Kind).Select(x => new { kind = x.Key, total = x.Count(), linked = x.Count(r => r.LinkedId != null) }).ToListAsync(ct);
            return Results.Ok(new
            {
                configured = o.Configured, enabled = o.Enabled,
                account = string.IsNullOrWhiteSpace(o.AccountId) ? null : o.AccountId.Trim().ToUpperInvariant(),
                sandbox = o.IsSandbox, scope = o.Scope, syncMinutes = o.SyncMinutes,
                writeBackEnabled = o.WriteBackEnabled, writeBackReady = o.WriteBackReady,
                counts, queued = await db.ErpOutbox.CountAsync(x => x.Status != "sent", ct),
            });
        }).RequireAny(Permissions.SettingsManage, Permissions.RolesManage);

        g.MapPost("/test", async (NetSuiteTestRequest req, NetSuiteSettingsStore store, NetSuiteClient ns, AuditTrail audit, CancellationToken ct) =>
        {
            NetSuiteOptions o;
            try { o = await store.ResolveAsync(req.Profile, ct); }
            catch (NetSuiteException e) { return Results.Ok(new { ok = false, auth = new { ok = false, message = e.Message, code = e.Code }, read = (object?)null }); }
            if (!o.Enabled)
                return Results.Ok(new { ok = false, auth = new { ok = false, message = NetSuiteSync.NotEnabled, code = "NOT_ENABLED" }, read = (object?)null });
            var result = await ns.TestAsync(o, ct);
            var who = result.Auth.Ok ? (result.Read?.Ok == true ? "sign-in ok, read ok" : "sign-in ok, read failed") : "sign-in failed";
            await audit.RecordAsync("test", "netsuite", o.Profile, $"Tested the NetSuite {o.Profile} connection: {who}.");
            return Results.Ok(new { ok = result.Ok, auth = Step(result.Auth), read = result.Read is null ? null : Step(result.Read) });
        }).RequireAny(Permissions.SettingsManage, Permissions.RolesManage);

        g.MapPost("/certificate", async (NetSuiteCertRequest req, NetSuiteSettingsStore store, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            try
            {
                var who = (await current.GetAsync())!.DisplayName;
                var (pem, notAfter, certificateIdCleared) = await store.GenerateAsync(req.Profile, req.Kind, who, ct);
                await audit.RecordAsync("edit", "netsuite", req.Profile, $"Generated a NetSuite certificate for {req.Profile}.");
                return Results.Ok(new { certificateNotAfter = notAfter, pem, certificateIdCleared });
            }
            catch (NetSuiteException e) { return Validate.Problem(e.Message); }
        }).RequireAny(Permissions.SettingsManage, Permissions.RolesManage);

        g.MapGet("/certificate", async (string profile, NetSuiteSettingsStore store, CancellationToken ct) =>
        {
            var pem = await store.CertificatePemAsync(profile, ct);
            if (pem is null) return Validate.Problem("There is no certificate to download yet. Generate one, or paste a private key that includes its certificate.", 404);
            return Results.File(Encoding.UTF8.GetBytes(pem), "application/x-pem-file", "torqd-netsuite-public.pem");
        }).RequireAny(Permissions.SettingsManage, Permissions.RolesManage);

        g.MapPost("/sync", async (SyncRequest req, NetSuiteSync sync, NetSuiteSettingsStore store, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            var o = await store.ResolveAsync(req.Profile, ct);
            if (!o.Enabled) return Validate.Problem(NetSuiteSync.NotEnabled, 409);
            if (!o.Configured) return Validate.Problem("NetSuite isn't connected yet. Save the connection or set the NetSuite settings on the server first.", 409);
            var kinds = string.IsNullOrWhiteSpace(req.Kind) ? NetSuiteSync.Kinds : [req.Kind];
            if (kinds.Any(k => !NetSuiteSync.Kinds.Contains(k))) return Validate.Problem("Kind must be item, vendor, customer or rma.");
            var who = (await current.GetAsync())!.DisplayName;
            var runs = new List<ErpSyncRun>();
            foreach (var k in kinds) runs.Add(await sync.PullAsync(k, who, req.Full, req.Profile, ct));
            await audit.RecordAsync("sync", "netsuite", "pull", $"Pulled from NetSuite: {string.Join(", ", runs.Select(r => $"{r.Kind} {r.Outcome} ({r.Read})"))}");
            return Results.Ok(runs);
        }).RequireAny(Permissions.SettingsManage, Permissions.RolesManage);

        g.MapPost("/push", async (NetSuiteTestRequest req, NetSuiteSync sync, NetSuiteSettingsStore store, CurrentUser current, CancellationToken ct) =>
        {
            var o = await store.ResolveAsync(req.Profile, ct);
            if (!o.Enabled) return Validate.Problem(NetSuiteSync.NotEnabled, 409);
            return Results.Ok(await sync.PushAsync((await current.GetAsync())!.DisplayName, req.Profile, ct));
        }).RequireAny(Permissions.SettingsManage, Permissions.RolesManage);

        g.MapGet("/runs", async (TorqdDb db) =>
            Results.Ok(await db.ErpSyncRuns.AsNoTracking().OrderByDescending(r => r.StartedAt).Take(100).ToListAsync())).RequireAny(Permissions.SettingsManage, Permissions.RolesManage);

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
        }).RequireAny(Permissions.SettingsManage, Permissions.RolesManage);

        g.MapGet("/outbox", async (TorqdDb db) =>
            Results.Ok(await db.ErpOutbox.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(200)
                .Select(x => new { x.Id, x.Kind, x.ExternalId, x.RecordType, x.Status, x.Attempts, x.LastError, x.ErpId, x.CreatedAt, x.CreatedByName, x.SentAt }).ToListAsync()))
            .RequireAny(Permissions.SettingsManage, Permissions.RolesManage);

        app.MapPost("/api/ncr/{id:guid}/mrb/{did:guid}/netsuite", async (Guid id, Guid did, TorqdDb db, NetSuiteSync sync, NetSuiteSettingsStore store, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            var o = await store.ResolveAsync(null, ct);
            if (!o.Enabled) return Validate.Problem(NetSuiteSync.NotEnabled, 409);
            var d = await db.MrbDispositions.FirstOrDefaultAsync(x => x.Id == did && x.NcrId == id, ct);
            if (d is null) return Results.NotFound();
            if (d.Disposition != "Scrap") return Validate.Problem("Only scrap dispositions are sent to NetSuite as inventory adjustments. Others are handled in NetSuite as usual.", 409);
            if (string.IsNullOrWhiteSpace(o.ScrapAccountId) || string.IsNullOrWhiteSpace(o.LocationId)) return Validate.Problem("Set NetSuite__ScrapAccountId and NetSuite__LocationId on the server first.", 409);
            var ncr = await db.NcrRecords.AsNoTracking().FirstAsync(n => n.Id == id, ct);
            var item = ncr.PartId is { } pid ? await db.ErpRecords.AsNoTracking().FirstOrDefaultAsync(r => r.Kind == "item" && r.LinkedId == pid, ct) : null;
            if (item is null) return Validate.Problem("This NCR's part isn't matched to a NetSuite item yet. Pull items from NetSuite first.", 409);
            var who = (await current.GetAsync())!.DisplayName;
            var queued = await sync.QueueMrbAsync(d, item.ErpId, who, ct);
            await audit.RecordAsync("edit", "ncr", id.ToString(), $"Queued MRB scrap × {d.Quantity} for NetSuite ({queued.ExternalId})");
            return Results.Ok(new { queued.Id, queued.ExternalId, queued.Status });
        }).RequireAny(Permissions.SettingsManage, Permissions.RolesManage);
    }

    static object Step(NetSuiteStep s) => new { ok = s.Ok, message = s.Message, code = s.Code };
}

public record SyncRequest(string? Kind, bool Full, string? Profile);
public record NetSuiteSaveRequest(NetSuiteProfileInput Profile);
public record NetSuiteTestRequest(string? Profile);
public record NetSuiteActiveRequest(string Profile);
public record NetSuiteCertRequest(string Profile, string Kind);
