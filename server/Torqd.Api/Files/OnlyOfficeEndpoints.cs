using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Engineering;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;

namespace Torqd.Api.Files;

/// <summary>
/// Connector for ONLYOFFICE Docs. Every route answers "not configured" until the document server URL,
/// its JWT secret and this app's public URL are set.
/// </summary>
public static class OnlyOfficeEndpoints
{
    public static string DocumentType(string ext) => ext switch
    {
        "xlsx" or "xlsm" or "xls" or "ods" or "csv" => "cell",
        "pptx" or "ppt" or "odp" => "slide",
        "pdf" => "pdf",
        _ => "word",
    };

    public static bool Editable(string ext) => ext is "xlsx" or "xlsm" or "xls" or "ods" or "csv" or "docx" or "docm" or "doc" or "odt" or "rtf" or "txt" or "pptx" or "pdf";

    public static void MapOnlyOffice(this WebApplication app)
    {
        app.MapGet("/api/files/{id:guid}/editor", async (Guid id, string? edit, TorqdDb db, CurrentUser current, IOptions<DocumentServerOptions> opt, DocumentApproval docs) =>
        {
            var o = opt.Value;
            if (!o.Configured) return Validate.Problem("The document server is not configured yet.", 503);
            var f = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (f is null) return Results.NotFound();
            var ext = FileNames.Extension(f.Name);
            if (!Editable(ext)) return Validate.Problem("This type of file doesn't open in the editor.", 415);
            var me = (await current.GetAsync())!;
            // Master files and Procedures files are edited directly: a check-out never gets in the way, and saving never changes the version.
            // Other files keep versioning, but share one editor session until the last person closes (the key does not include the version number).
            var inPlace = await docs.SavesInPlaceAsync(f);
            var free = inPlace || f.CheckedOutById is null || f.CheckedOutById == me.Id;
            bool canEdit;
            // A filled form can only change while it's a Draft.
            var filledStatus = await db.FilledForms.Where(x => x.FileId == f.Id).Select(x => x.Status).FirstOrDefaultAsync();
            var draft = filledStatus is null || filledStatus == FilledStatus.Draft;
            if (f.WorkOrderId is { } woId)
            {
                // Files on a work order (attachments and forms filled on it): edited by people who work orders, while the order is open.
                if (!await current.HasAsync(Permissions.WoView)) return Validate.Problem("You don't have access to this file.", 403);
                var open = await db.WorkOrders.AnyAsync(w => w.Id == woId && WoStatus.Open.Contains(w.Status));
                canEdit = open && free && draft && (await current.HasAsync(Permissions.WoWork) || await current.HasAsync(Permissions.FormsFill));
            }
            else if (f.Scope == FileScope.Form)
            {
                // A blank form opens read-only, so filling it in can't change the blank; people fill a copy. Editing the blank itself (a new
                // version of the blank) is only when asked for (edit=blank) by someone who manages blanks.
                if (!await current.HasAsync(Permissions.FormsView)) return Validate.Problem("You don't have access to this file.", 403);
                canEdit = free && edit == "blank" && await current.HasAsync(Permissions.FormsManage);
            }
            else if (f.Scope == FileScope.Filled)
            {
                if (!await current.HasAsync(Permissions.FormsView)) return Validate.Problem("You don't have access to this file.", 403);
                canEdit = free && draft && await current.HasAsync(Permissions.FormsFilledEdit);
            }
            else
            {
                if (!await current.HasAsync(Permissions.FilesView)) return Validate.Problem("You don't have access to this file.", 403);
                canEdit = free && await current.HasAsync(Permissions.FilesUpload);
            }
            if (f.LockedAt is not null) canEdit = false; // a completed Validation or Development record opens view-only for everyone
            var exp = DateTimeOffset.UtcNow.AddHours(8).ToUnixTimeSeconds();
            var appUrl = o.AppUrl.TrimEnd('/');
            var contentToken = Jwt.Sign(new { purpose = "content", fileId = id, version = f.CurrentVersion, exp }, o.JwtSecret);
            var callbackToken = Jwt.Sign(new { purpose = "callback", fileId = id, exp }, o.JwtSecret);
            var config = new Dictionary<string, object>
            {
                ["documentType"] = DocumentType(ext),
                // Full desktop layout: the whole ribbon across the top, like the desktop apps.
                ["type"] = "desktop",
                ["width"] = "100%",
                ["height"] = "100%",
                ["document"] = new Dictionary<string, object>
                {
                    ["fileType"] = ext,
                    ["key"] = $"{id:N}-{f.EditorRev}",
                    ["title"] = f.Name,
                    ["url"] = $"{appUrl}/api/onlyoffice/content/{id}?t={contentToken}",
                    ["permissions"] = new { edit = canEdit, download = true, print = true },
                },
                ["editorConfig"] = new Dictionary<string, object>
                {
                    ["mode"] = canEdit ? "edit" : "view",
                    ["callbackUrl"] = $"{appUrl}/api/onlyoffice/callback/{id}?t={callbackToken}",
                    ["user"] = new { id = me.Id.ToString(), name = me.DisplayName },
                    ["customization"] = new { forcesave = true, compactHeader = false, compactToolbar = false, toolbarNoTabs = false, hideRightMenu = false },
                },
            };
            config["token"] = Jwt.Sign(config, o.JwtSecret);
            return Results.Ok(new { documentServerUrl = o.Url.TrimEnd('/'), config, savesInPlace = inPlace });
        }).RequireAny(Permissions.FilesView, Permissions.WoView, Permissions.FormsView, Permissions.EngView);

        // The document server fetches the file here. No cookie: the signed token is the permission.
        app.MapGet("/api/onlyoffice/content/{id:guid}", async (Guid id, string? t, TorqdDb db, IFileStore store, IOptions<DocumentServerOptions> opt, CancellationToken ct) =>
        {
            var o = opt.Value;
            if (!o.Configured) return Results.StatusCode(503);
            var p = Jwt.Verify(t, o.JwtSecret);
            if (p is not { } payload || !Matches(payload, "content", id) || !payload.TryGetProperty("version", out var ve) || !ve.TryGetInt32(out var version))
                return Results.Unauthorized();
            var f = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            var v = await db.FileVersions.AsNoTracking().FirstOrDefaultAsync(x => x.FileId == id && x.Number == version, ct);
            if (f is null || v is null) return Results.NotFound();
            return Results.File(await store.OpenReadAsync(v.StorageKey, ct), f.ContentType, f.Name);
        });

        // The document server sends saves here. Saved documents become a new version under the same name.
        app.MapPost("/api/onlyoffice/callback/{id:guid}", async (Guid id, string? t, HttpRequest request, TorqdDb db, FileService files,
            IOptions<DocumentServerOptions> opt, IHttpClientFactory http, DocumentApproval docs, AuditTrail audit, CancellationToken ct) =>
        {
            var o = opt.Value;
            if (!o.Configured) return Results.StatusCode(503);
            if (Jwt.Verify(t, o.JwtSecret) is not { } cb || !Matches(cb, "callback", id)) return Results.Unauthorized();

            JsonElement body;
            try { body = await JsonSerializer.DeserializeAsync<JsonElement>(request.Body, cancellationToken: ct); }
            catch { return Results.Json(new { error = 1 }); }

            // The body must carry the document server's own signature, in the body or in the Authorization header.
            JsonElement? signed = null;
            if (body.ValueKind == JsonValueKind.Object && body.TryGetProperty("token", out var bt)) signed = Jwt.Verify(bt.GetString(), o.JwtSecret);
            else if (request.Headers.Authorization.ToString() is { Length: > 7 } auth && auth.StartsWith("Bearer "))
            {
                var h = Jwt.Verify(auth[7..], o.JwtSecret);
                signed = h is { } hp && hp.TryGetProperty("payload", out var inner) ? inner : h;
            }
            if (signed is not { } data) return Results.Unauthorized();

            var status = data.TryGetProperty("status", out var st) && st.TryGetInt32(out var s) ? s : 0;
            if (status is not (2 or 6)) return Results.Json(new { error = 0 });

            var url = data.TryGetProperty("url", out var u) ? u.GetString() : null;
            if (!SameServer(url, o.Url)) return Results.Json(new { error = 1 });

            var f = await db.Files.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (f is null || f.LockedAt is not null) return Results.Json(new { error = 1 });
            Guid? userId = data.TryGetProperty("users", out var users) && users.ValueKind == JsonValueKind.Array && users.GetArrayLength() > 0
                && Guid.TryParse(users[0].GetString(), out var uid) ? uid : null;
            var user = userId is { } x ? await db.Users.AsNoTracking().FirstOrDefaultAsync(z => z.Id == x, ct) : null;

            using var client = http.CreateClient("onlyoffice");
            await using var stream = await client.GetStreamAsync(url, ct);
            var who = new Actor(user?.Id, user?.DisplayName);
            audit.ActAs(user?.Id, user is null ? null : AuditScope.NameFor(user.Email, user.DisplayName)); // the editor calls without a cookie; the history names the person it says saved
            if (await docs.SavesInPlaceAsync(f, ct))
            {
                // Saved in place. A save while the editor stays open (6) keeps the same editor key; the final save (2) starts a fresh one.
                var saved = await files.SaveInPlaceAsync(f, stream, who, endOfSession: status == 2, ct);
                return Results.Json(new { error = saved.Outcome == "saved" ? 0 : 1 });
            }
            var r = await files.AddVersionAsync(f, stream, who, "Saved from the editor", ct);
            if (r.Outcome == "versioned" && status == 2) await files.EndEditorSessionAsync(f, ct);
            return Results.Json(new { error = r.Outcome == "versioned" ? 0 : 1 });
        });
    }

    private static bool Matches(JsonElement p, string purpose, Guid id) =>
        p.TryGetProperty("purpose", out var pu) && pu.GetString() == purpose &&
        p.TryGetProperty("fileId", out var fi) && Guid.TryParse(fi.GetString(), out var g) && g == id;

    /// <summary>Only fetch saved documents from the configured document server, never from an address in the request.</summary>
    public static bool SameServer(string? url, string serverUrl) =>
        Uri.TryCreate(url, UriKind.Absolute, out var a) && Uri.TryCreate(serverUrl, UriKind.Absolute, out var b) &&
        a.Scheme == b.Scheme && string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase) && a.Port == b.Port;
}
