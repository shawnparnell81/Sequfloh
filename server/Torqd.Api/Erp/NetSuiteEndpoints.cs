using System.Text;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;

namespace Torqd.Api.Erp;

/// <summary>Admin &gt; NetSuite: the connection profiles, a test, and the public certificate. No sync and no record writes.</summary>
public static class NetSuiteEndpoints
{
    public const string SyncOff = "NetSuite sync is not turned on. This page only stores the connection and tests it. Inventory, warehouse, shipping and receiving stay in NetSuite.";

    public static void MapNetSuite(this WebApplication app)
    {
        var g = app.MapGroup("/api/netsuite");

        g.MapGet("/settings", async (NetSuiteSettingsStore store, CancellationToken ct) =>
        {
            try { return Results.Ok(await store.PublicAsync(ct)); }
            catch (NetSuiteException e) { return Validate.Problem(e.Message, 409); }
        }).RequireAny(Permissions.ErpView);

        g.MapPut("/settings", async (NetSuiteSaveRequest req, NetSuiteSettingsStore store, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            try
            {
                var who = (await current.GetAsync())!.DisplayName;
                await store.SaveAsync(req.Active, req.Profile, who, ct);
                await audit.RecordAsync("edit", "netsuite", req.Profile.Profile, $"Saved the NetSuite {req.Profile.Profile} connection.");
                return Results.Ok(await store.PublicAsync(ct));
            }
            catch (NetSuiteException e) { return Validate.Problem(e.Message); }
        }).RequireAny(Permissions.ErpManage);

        g.MapPost("/test", async (NetSuiteTestRequest req, NetSuiteSettingsStore store, NetSuiteClient ns, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            NetSuiteOptions? o;
            try { o = await store.LoadAsync(req.Profile, ct); }
            catch (NetSuiteException e) { return Results.Ok(new { ok = false, auth = new { ok = false, message = e.Message, code = e.Code }, read = (object?)null }); }
            o ??= new NetSuiteOptions { Profile = req.Profile is "production" or "sandbox" ? req.Profile : "sandbox" };
            var result = await ns.TestAsync(o, ct);
            var who = result.Auth.Ok ? (result.Read?.Ok == true ? "sign-in ok, read ok" : "sign-in ok, read failed") : "sign-in failed";
            await audit.RecordAsync("test", "netsuite", o.Profile, $"Tested the NetSuite {o.Profile} connection: {who}.");
            return Results.Ok(new { ok = result.Ok, auth = Step(result.Auth), read = result.Read is null ? null : Step(result.Read) });
        }).RequireAny(Permissions.ErpManage);

        g.MapPost("/certificate", async (NetSuiteCertRequest req, NetSuiteSettingsStore store, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            try
            {
                var who = (await current.GetAsync())!.DisplayName;
                var (pem, notAfter) = await store.GenerateAsync(req.Profile, req.Kind, who, ct);
                await audit.RecordAsync("edit", "netsuite", req.Profile, $"Generated a NetSuite certificate for {req.Profile}.");
                return Results.Ok(new { certificateNotAfter = notAfter, pem });
            }
            catch (NetSuiteException e) { return Validate.Problem(e.Message); }
        }).RequireAny(Permissions.ErpManage);

        g.MapGet("/certificate", async (string profile, NetSuiteSettingsStore store, CancellationToken ct) =>
        {
            var pem = await store.CertificatePemAsync(profile, ct);
            if (pem is null) return Validate.Problem("There is no certificate to download yet. Generate one, or paste a private key that includes its certificate.", 404);
            return Results.File(Encoding.UTF8.GetBytes(pem), "application/x-pem-file", "torqd-netsuite-public.pem");
        }).RequireAny(Permissions.ErpManage);

        g.MapPost("/sync", () => Validate.Problem(SyncOff, 409)).RequireAny(Permissions.ErpManage);
        g.MapPost("/push", () => Validate.Problem(SyncOff, 409)).RequireAny(Permissions.ErpManage);

        // Kept so an old screen cannot create an inventory adjustment. Inventory stays in NetSuite.
        app.MapPost("/api/ncr/{id:guid}/mrb/{did:guid}/netsuite", () =>
            Validate.Problem("TORQ'D does not create inventory records. Inventory, warehouse, shipping and receiving stay in NetSuite.", 409))
            .RequireAny(Permissions.ErpManage);
    }

    static object Step(NetSuiteStep s) => new { ok = s.Ok, message = s.Message, code = s.Code };
}

public record NetSuiteSaveRequest(string Active, NetSuiteProfileInput Profile);
public record NetSuiteTestRequest(string? Profile);
public record NetSuiteCertRequest(string Profile, string Kind);
