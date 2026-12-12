using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;

namespace Torqd.Api.Sync;

public static class XDriveEndpoints
{
    public static void MapXDriveSync(this WebApplication app)
    {
        // ---------- Admin: on/off, the sync key and the sync log ----------
        var admin = app.MapGroup("/api/admin/xdrive").RequireAny(Permissions.SettingsManage);

        admin.MapGet("", async (TorqdDb db) =>
        {
            var s = await db.Settings.AsNoTracking().Where(x => x.Key.StartsWith("xdrive.")).ToDictionaryAsync(x => x.Key, x => x.Value);
            var runs = await db.XDriveRuns.AsNoTracking().OrderByDescending(r => r.LastAt).Take(30).ToListAsync();
            var flagged = new[] { "conflict", "locked", "review", "error" };
            var items = await db.XDriveItems.AsNoTracking().Where(i => flagged.Contains(i.LastOutcome)).OrderByDescending(i => i.LastSeenAt).Take(200)
                .Select(i => new { i.Target, i.Path, outcome = i.LastOutcome, message = i.LastMessage, at = i.LastSeenAt }).ToListAsync();
            return Results.Ok(new
            {
                enabled = s.GetValueOrDefault(XDriveKeys.Enabled) == "true",
                hasKey = s.ContainsKey(XDriveKeys.KeyHash),
                keyMadeAt = s.GetValueOrDefault(XDriveKeys.KeyMadeAt),
                keyMadeBy = s.GetValueOrDefault(XDriveKeys.KeyMadeBy),
                runs = runs.Select(r => new { r.Id, r.Kind, r.Computer, r.StartedAt, r.LastAt, r.EndedAt, r.Scanned, r.Added, r.Updated, r.Unchanged, r.Skipped, r.Errors, r.Notes }),
                flagged = items,
                synced = await db.XDriveItems.CountAsync(i => i.LastOutcome == "added" || i.LastOutcome == "updated" || i.LastOutcome == "unchanged"),
            });
        });

        admin.MapPut("", async (XDriveSettingsSave req, TorqdDb db, AuditTrail audit) =>
        {
            await SetAsync(db, XDriveKeys.Enabled, req.Enabled ? "true" : "false");
            await db.SaveChangesAsync();
            await audit.RecordAsync("setting", "xdrive", XDriveKeys.Enabled, req.Enabled ? "Turned X: Drive sync on" : "Turned X: Drive sync off");
            return Results.Ok(new { enabled = req.Enabled });
        });

        // The key is shown once, here; only its hash is kept. Making a new key replaces the old one.
        admin.MapPost("/key", async (TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var key = XDriveKeys.NewKey();
            var me = await current.GetAsync();
            await SetAsync(db, XDriveKeys.KeyHash, XDriveKeys.Hash(key));
            await SetAsync(db, XDriveKeys.KeyMadeAt, DateTime.UtcNow.ToString("O"));
            await SetAsync(db, XDriveKeys.KeyMadeBy, AuditScope.NameFor(me?.Email, me?.DisplayName));
            await db.SaveChangesAsync();
            await audit.RecordAsync("setting", "xdrive", XDriveKeys.KeyHash, "Made a new X: Drive sync key");
            return Results.Ok(new { key });
        });

        admin.MapDelete("/key", async (TorqdDb db, AuditTrail audit) =>
        {
            var keys = new[] { XDriveKeys.KeyHash, XDriveKeys.KeyMadeAt, XDriveKeys.KeyMadeBy };
            var rows = await db.Settings.Where(x => keys.Contains(x.Key)).ToListAsync();
            if (rows.Count == 0) return Results.Ok(new { hasKey = false });
            db.Settings.RemoveRange(rows);
            await db.SaveChangesAsync();
            await audit.RecordAsync("setting", "xdrive", XDriveKeys.KeyHash, "Revoked the X: Drive sync key");
            return Results.Ok(new { hasKey = false });
        });

        // ---------- The sync program on the X: drive computer (sync key, no sign-in) ----------
        var sync = app.MapGroup("/api/xdrive");
        sync.AddEndpointFilter(async (ctx, next) =>
        {
            if (Demo.DemoMode.On(ctx.HttpContext.RequestServices.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()))
                return Results.Json(new { error = "X: Drive sync is turned off in this demo." }, statusCode: 403);
            var http = ctx.HttpContext;
            var db = http.RequestServices.GetRequiredService<TorqdDb>();
            var s = await db.Settings.AsNoTracking().Where(x => x.Key == XDriveKeys.KeyHash || x.Key == XDriveKeys.Enabled).ToDictionaryAsync(x => x.Key, x => x.Value);
            var auth = http.Request.Headers.Authorization.ToString();
            var given = auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? auth[7..].Trim() : "";
            if (given.Length == 0 || !s.TryGetValue(XDriveKeys.KeyHash, out var stored)
                || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(XDriveKeys.Hash(given)), Encoding.ASCII.GetBytes(stored)))
                return Results.Json(new { error = "The sync key isn't right. Make a new key in Admin > X: Drive sync and paste it into the config file." }, statusCode: 401);
            if (s.GetValueOrDefault(XDriveKeys.Enabled) != "true")
                return Results.Json(new { error = "X: Drive sync is turned off. Tick \"Turn on X: Drive sync\" in Admin > X: Drive sync." }, statusCode: 403);
            http.RequestServices.GetRequiredService<AuditTrail>().ActAs(null, XDriveKeys.ActorName);
            return await next(ctx);
        });

        sync.MapGet("/ping", () => Results.Ok(new { ok = true }));

        sync.MapPost("/check", async (SyncCheckRequest req, XDriveSync svc, CancellationToken ct) =>
        {
            if (req.Items is null || req.Items.Count == 0) return Results.Ok(new { results = Array.Empty<object>() });
            if (req.Items.Count > XDriveKeys.MaxBatch) return Validate.Problem($"Send at most {XDriveKeys.MaxBatch} paths at a time.");
            if (req.RunId == Guid.Empty) return Validate.Problem("A run id is required.");
            return Results.Ok(new { results = await svc.CheckAsync(req, ct) });
        });

        sync.MapPost("/folders", async (SyncFoldersRequest req, XDriveSync svc, CancellationToken ct) =>
        {
            if (req.Folders is null || req.Folders.Count == 0) return Results.Ok(new { results = Array.Empty<object>() });
            if (req.Folders.Count > XDriveKeys.MaxBatch) return Validate.Problem($"Send at most {XDriveKeys.MaxBatch} folders at a time.");
            if (req.RunId == Guid.Empty) return Validate.Problem("A run id is required.");
            return Results.Ok(new { results = await svc.SyncFoldersAsync(req, ct) });
        });

        sync.MapPost("/upload", async (HttpRequest request, XDriveSync svc, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) return Validate.Problem("Send the file as a form upload.");
            var form = await request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file");
            if (file is null) return Validate.Problem("The file is missing.");
            if (!Guid.TryParse(form["runId"], out var runId) || runId == Guid.Empty) return Validate.Problem("A run id is required.");
            if (!long.TryParse(form["size"], out var size)) return Validate.Problem("The size is missing.");
            if (!DateTime.TryParse(form["modified"], null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var modified))
                return Validate.Problem("The last-modified time is missing.");
            var item = new SyncCheckItem(form["target"].ToString(), form["path"].ToString(), size, DateTime.SpecifyKind(modified, DateTimeKind.Utc), form["sha256"].ToString() is { Length: > 0 } h ? h : null);
            if (item.Sha256 is null) return Validate.Problem("The hash is missing.");
            var (outcome, message, id) = await svc.UploadAsync(item, file, runId, form["kind"], form["computer"], ct);
            return Results.Ok(new { outcome, message, id });
        });

        sync.MapPost("/runs/{id:guid}/end", async (Guid id, SyncRunEnd req, TorqdDb db, XDriveSync svc, CancellationToken ct) =>
        {
            var run = await db.XDriveRuns.FirstOrDefaultAsync(r => r.Id == id, ct);
            if (run is null)
            {
                // a pass that found nothing new or changed still shows in the log
                run = await svc.RunAsync(id, null, null, ct);
            }
            run.Scanned = Math.Max(run.Scanned, req.Scanned);
            foreach (var e in (req.Errors ?? []).Take(50))
            {
                run.Errors++;
                run.Note($"{e.Path}: {e.Message}");
            }
            run.EndedAt = run.LastAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { ok = true });
        });
    }

    private static async Task SetAsync(TorqdDb db, string key, string value)
    {
        var row = await db.Settings.FirstOrDefaultAsync(x => x.Key == key);
        if (row is null) db.Settings.Add(new AppSetting { Key = key, Value = value });
        else row.Value = value;
    }
}
