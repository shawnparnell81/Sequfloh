using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;

namespace Torqd.Api.Files;

/// <summary>
/// Documents uploaded on a tab. They live in the File Room under "Tab documents" / the tab's folder,
/// using the same file storage as everything else. Any signed-in person can upload. Deleting still needs Delete files.
/// </summary>
public static class TabFiles
{
    public const string RootName = "Tab documents";

    /// <summary>Folder key for a module or admin page → the folder name under <see cref="RootName"/>.</summary>
    public static readonly Dictionary<string, string> Labels = new()
    {
        ["floor"] = "Floor",
        ["my-day"] = "My Day",
        ["work-orders"] = "Work Orders",
        ["repair"] = "Repair",
        ["projects"] = "Projects",
        ["time"] = "Time",
        ["quality"] = "Quality Dashboard",
        ["inspection"] = "Inspection",
        ["fai"] = "FAI",
        ["ncr"] = "NCR",
        ["capa"] = "CAPA",
        ["complaints"] = "Complaints",
        ["suppliers"] = "Suppliers",
        ["calibration"] = "Calibration",
        ["audits"] = "Audits",
        ["part-master"] = "Part Master",
        ["history"] = "Revision history",
        ["product-lines"] = "Product lines",
        ["development"] = "Development",
        ["apqp"] = "APQP",
        ["ppap"] = "PPAP",
        ["pfmea"] = "PFMEA",
        ["control-plans"] = "Control Plans",
        ["master-documents"] = "Master Documents",
        ["blank-forms"] = "Blank forms",
        ["filled-forms"] = "Filled forms",
        ["built-forms"] = "Built forms",
        ["template-library"] = "Template library",
        ["form-records"] = "Records",
        ["assignments"] = "Product-line assignments",
        ["chargebacks"] = "Chargebacks",
        ["monthly"] = "Monthly",
        ["time-reports"] = "Time reports",
        ["wo-reports"] = "Work orders",
        ["monthly-quality"] = "Monthly quality",
        ["messages"] = "Messages",
        ["admin"] = "Admin",
        ["users"] = "Users",
        ["roles"] = "Roles",
        ["audit-trail"] = "Audit trail",
        ["customers"] = "Customers",
        ["brands"] = "Brands",
        ["wo-types"] = "Work order types",
        ["sign-in"] = "Sign-in",
        ["document-settings"] = "Document settings",
        ["imports"] = "Imports",
        ["xdrive"] = "X Drive sync",
        ["netsuite"] = "NetSuite",
        ["company"] = "Company",
        ["settings"] = "Settings",
        ["dropdowns"] = "Dropdown lists",
        ["sites"] = "Sites",
    };

    public static void Map(RouteGroupBuilder g)
    {
        g.MapGet("/tabs/{key}", async (string key, TorqdDb db) =>
        {
            if (!Labels.TryGetValue(key, out var label)) return Results.NotFound();
            var folderId = await FindAsync(db, label);
            var files = new List<TabDoc>();
            if (folderId is { } id) await CollectAsync(db, id, "", files);
            return Results.Ok(new { key, place = $"{RootName} / {label}", files });
        }).RequireAny();

        g.MapPost("/tabs/{key}/upload", async (string key, HttpRequest request, TorqdDb db, FileService files, CurrentUser current, CancellationToken ct) =>
        {
            if (!Labels.TryGetValue(key, out var label)) return Results.NotFound();
            if (!request.HasFormContentType) return Validate.Problem("Send the files as a form upload.");
            var form = await request.ReadFormAsync(ct);
            var uploads = form.Files.GetFiles("files");
            if (uploads.Count == 0) return Validate.Problem("Choose at least one file.");
            var actor = await FileEndpoints.ActorAsync(current);
            var (root, err) = await files.EnsureFolderPathAsync(null, [RootName, label], actor);
            if (err is not null || root is null) return Validate.Problem(err ?? "Couldn't open the tab folder.");
            var mode = form["mode"] == "version" ? AddMode.Version : AddMode.New;
            var paths = form["paths"];
            var results = new List<object>();
            for (var i = 0; i < uploads.Count; i++)
            {
                var up = uploads[i];
                var path = i < paths.Count && !string.IsNullOrEmpty(paths[i]) ? paths[i]! : up.FileName;
                var segs = FileNames.SplitPath(path);
                if (segs is null) { results.Add(new { path, outcome = "invalid", message = "That path isn't allowed." }); continue; }
                var (target, pathErr) = await files.EnsureFolderPathAsync(root, segs[..^1], actor);
                if (pathErr is not null) { results.Add(new { path, outcome = "invalid", message = pathErr }); continue; }
                await using var s = up.OpenReadStream();
                var r = await files.AddAsync(target, segs[^1], s, mode, actor, null, ct);
                results.Add(new { path, outcome = r.Outcome, fileId = r.File?.Id, message = r.Message });
            }
            return Results.Ok(new { results });
        }).RequireAny();

        g.MapGet("/tabs/{key}/files/{id:guid}/content", async (string key, Guid id, TorqdDb db, IFileStore store, CancellationToken ct) =>
        {
            if (!Labels.TryGetValue(key, out var label)) return Results.NotFound();
            var folderId = await FindAsync(db, label);
            var file = await db.Files.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id && f.Scope == FileScope.Files && f.ArchivedAt == null, ct);
            if (folderId is null || file is null || !await UnderAsync(db, file.FolderId, folderId.Value)) return Results.NotFound();
            var ver = await db.FileVersions.AsNoTracking().FirstOrDefaultAsync(v => v.FileId == file.Id && v.Number == file.CurrentVersion, ct);
            if (ver is null) return Results.NotFound();
            return Results.File(await store.OpenReadAsync(ver.StorageKey, ct), file.ContentType, file.Name);
        }).RequireAny();
    }

    public record TabDoc(Guid Id, string Name, string Path, long Size, DateTime UpdatedAt);

    static async Task<Guid?> FindAsync(TorqdDb db, string label)
    {
        var root = await db.Folders.AsNoTracking().FirstOrDefaultAsync(f => f.ParentId == null && f.NameKey == FileNames.Key(RootName));
        if (root is null) return null;
        var child = await db.Folders.AsNoTracking().FirstOrDefaultAsync(f => f.ParentId == root.Id && f.NameKey == FileNames.Key(label));
        return child?.Id;
    }

    static async Task<bool> UnderAsync(TorqdDb db, Guid? folderId, Guid tabFolderId)
    {
        var guard = 0;
        while (folderId is { } id && guard++ < 200)
        {
            if (id == tabFolderId) return true;
            folderId = await db.Folders.Where(f => f.Id == id).Select(f => f.ParentId).FirstOrDefaultAsync();
        }
        return false;
    }

    static async Task CollectAsync(TorqdDb db, Guid folderId, string prefix, List<TabDoc> into)
    {
        var files = await db.Files.AsNoTracking().Where(f => f.FolderId == folderId && f.Scope == FileScope.Files && f.ArchivedAt == null).OrderBy(f => f.NameKey).ToListAsync();
        foreach (var f in files) into.Add(new TabDoc(f.Id, f.Name, prefix + f.Name, f.Size, f.UpdatedAt));
        foreach (var sub in await db.Folders.AsNoTracking().Where(f => f.ParentId == folderId).OrderBy(f => f.NameKey).ToListAsync())
            await CollectAsync(db, sub.Id, prefix + sub.Name + "/", into);
    }
}
