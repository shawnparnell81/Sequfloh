using System.IO.Compression;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Engineering;
using Torqd.Api.Services;

namespace Torqd.Api.Files;

public record FolderCreate(Guid? ParentId, string Name);
public record FolderUpdate(string Name, Guid? ParentId);
public record FileUpdate(string Name, Guid? FolderId);

public static class FileEndpoints
{
    public static void MapFiles(this WebApplication app)
    {
        var g = app.MapGroup("/api/files");
        TabFiles.Map(g);

        // ---------- Browse ----------
        g.MapGet("/browse", async (Guid? folderId, bool? archived, TorqdDb db, FileService files) =>
        {
            Folder? folder = null;
            if (folderId is { } fid && (folder = await db.Folders.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fid)) is null) return Results.NotFound();
            var folders = await db.Folders.AsNoTracking().Where(f => f.ParentId == folderId).OrderBy(f => f.NameKey)
                .Select(f => new
                {
                    f.Id, f.Name, f.UpdatedAt,
                    items = db.Folders.Count(c => c.ParentId == f.Id) + db.Files.Count(c => c.FolderId == f.Id && c.Scope == FileScope.Files && c.ArchivedAt == null),
                }).ToListAsync();
            // Archived files are left out unless asked for; then only the archived ones in this folder are listed.
            var showArchived = archived == true;
            var list = await db.Files.AsNoTracking().Where(f => f.FolderId == folderId && f.Scope == FileScope.Files && (showArchived ? f.ArchivedAt != null : f.ArchivedAt == null)).OrderBy(f => f.NameKey).ToListAsync();
            var archivedHere = await db.Files.CountAsync(f => f.FolderId == folderId && f.Scope == FileScope.Files && f.ArchivedAt != null);
            var trail = await files.BreadcrumbAsync(folderId);
            return Results.Ok(new
            {
                folder = folder is null ? null : new { folder.Id, folder.Name, folder.ParentId },
                breadcrumb = trail.Select(f => new { f.Id, f.Name }),
                folders,
                files = list.Select(f => FileDto(f)),
                archivedHere,
            });
        }).RequireAny(Permissions.FilesView);

        g.MapGet("/folders", async (TorqdDb db) =>
        {
            var all = await db.Folders.AsNoTracking().ToListAsync();
            var byId = all.ToDictionary(f => f.Id);
            string PathOf(Folder f)
            {
                var parts = new List<string>();
                var cur = f;
                var guard = 0;
                while (cur is not null && guard++ < 200) { parts.Insert(0, cur.Name); cur = cur.ParentId is { } p && byId.TryGetValue(p, out var pf) ? pf : null; }
                return string.Join(" / ", parts);
            }
            return all.Select(f => new { f.Id, path = PathOf(f) }).OrderBy(f => f.path, StringComparer.OrdinalIgnoreCase);
        }).RequireAny(Permissions.FilesView);

        // ---------- Folders ----------
        g.MapPost("/folders", async (FolderCreate req, TorqdDb db, FileService files, CurrentUser current) =>
        {
            if (req.ParentId is { } p && !await db.Folders.AnyAsync(f => f.Id == p)) return Results.NotFound();
            var (folder, err) = await files.CreateFolderAsync(req.ParentId, req.Name, await ActorAsync(current));
            return folder is null ? Validate.Problem(err!, err!.Contains("already") ? 409 : 400) : Results.Created($"/api/files/folders/{folder.Id}", new { id = folder.Id });
        }).RequireAny(Permissions.FilesUpload);

        g.MapPut("/folders/{id:guid}", async (Guid id, FolderUpdate req, TorqdDb db, FileService files, AuditTrail audit) =>
        {
            var folder = await db.Folders.FirstOrDefaultAsync(f => f.Id == id);
            if (folder is null) return Results.NotFound();
            if (req.ParentId is { } p)
            {
                if (!await db.Folders.AnyAsync(f => f.Id == p)) return Results.NotFound();
                if ((await files.DescendantFolderIdsAsync(id)).Contains(p)) return Validate.Problem("A folder can't go inside itself.", 409);
            }
            var err = FileNames.Problem(req.Name) ?? await files.NameClashAsync(req.ParentId, req.Name, exceptFolder: id);
            if (err is not null) return Validate.Problem(err, err.Contains("already") ? 409 : 400);
            var was = folder.Name;
            folder.Name = req.Name;
            folder.NameKey = FileNames.Key(req.Name);
            folder.ParentId = req.ParentId;
            folder.UpdatedAt = DateTime.UtcNow;
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException e) when (FileService.IsUnique(e)) { return Validate.Problem("Something with that name is already here.", 409); }
            await audit.RecordAsync("edit", "folder", id.ToString(), was == req.Name ? $"Moved folder {req.Name}" : $"Renamed folder {was} to {req.Name}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.FilesEdit);

        g.MapDelete("/folders/{id:guid}", async (Guid id, TorqdDb db, FileService files, CurrentUser current, CancellationToken ct) =>
        {
            var folder = await db.Folders.FirstOrDefaultAsync(f => f.Id == id, ct);
            if (folder is null) return Results.NotFound();
            var err = await files.DeleteFolderAsync(folder, await ActorAsync(current), ct);
            return err is null ? Results.NoContent() : Validate.Problem(err, 409);
        }).RequireAny(Permissions.FilesDelete);

        // ---------- Upload (files and whole folders) ----------
        g.MapPost("/upload", async (HttpRequest request, TorqdDb db, FileService files, CurrentUser current, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) return Validate.Problem("Send the files as a form upload.");
            var form = await request.ReadFormAsync(ct);
            var folderId = ParseGuid(form["folderId"]);
            if (folderId is { } f0 && !await db.Folders.AnyAsync(f => f.Id == f0, ct)) return Results.NotFound();
            var mode = form["mode"] == "version" ? AddMode.Version : AddMode.New;
            var uploads = form.Files.GetFiles("files");
            if (uploads.Count == 0) return Validate.Problem("Choose at least one file.");
            var paths = form["paths"];
            var actor = await ActorAsync(current);
            var results = new List<object>();
            for (var i = 0; i < uploads.Count; i++)
            {
                var up = uploads[i];
                var path = i < paths.Count && !string.IsNullOrEmpty(paths[i]) ? paths[i]! : up.FileName;
                var segs = FileNames.SplitPath(path);
                if (segs is null) { results.Add(new { path, outcome = "invalid", message = "That path isn't allowed." }); continue; }
                var (target, err) = await files.EnsureFolderPathAsync(folderId, segs[..^1], actor);
                if (err is not null) { results.Add(new { path, outcome = "invalid", message = err }); continue; }
                await using var s = up.OpenReadStream();
                var r = await files.AddAsync(target, segs[^1], s, mode, actor, null, ct);
                results.Add(new { path, outcome = r.Outcome, fileId = r.File?.Id, message = r.Message });
            }
            return Results.Ok(new { results });
        }).RequireAny(Permissions.FilesUpload);

        // ---------- Import a zip as folders and files ----------
        g.MapPost("/import", async (HttpRequest request, TorqdDb db, FileService files, CurrentUser current, IConfiguration config, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) return Validate.Problem("Send the zip as a form upload.");
            var form = await request.ReadFormAsync(ct);
            var zipFile = form.Files.GetFile("file");
            if (zipFile is null) return Validate.Problem("Choose a zip file.");
            var folderId = ParseGuid(form["folderId"]);
            if (folderId is { } f0 && !await db.Folders.AnyAsync(f => f.Id == f0, ct)) return Results.NotFound();
            var mode = form["mode"] == "version" ? AddMode.Version : AddMode.New;
            var maxEntries = config.GetValue("Files:MaxImportEntries", 10000);
            var maxBytes = config.GetValue("Files:MaxImportMb", 2048L) * 1024 * 1024;
            var actor = await ActorAsync(current);

            var temp = Path.GetTempFileName();
            try
            {
                await using (var t = File.Create(temp)) await zipFile.CopyToAsync(t, ct);
                ZipArchive zip;
                try { zip = ZipFile.OpenRead(temp); } catch { return Validate.Problem("That file isn't a readable zip."); }
                using (zip)
                {
                    if (zip.Entries.Count > maxEntries) return Validate.Problem($"The zip has more than {maxEntries} items.");
                    if (zip.Entries.Sum(e => e.Length) > maxBytes) return Validate.Problem("The zip is too large once unpacked.");
                    var results = new List<object>();
                    foreach (var entry in zip.Entries)
                    {
                        if (entry.FullName.StartsWith("__MACOSX/", StringComparison.Ordinal)) continue; // Mac resource data, not real files
                        var segs = FileNames.SplitPath(entry.FullName);
                        if (segs is null) { results.Add(new { path = entry.FullName, outcome = "invalid", message = "That path isn't allowed." }); continue; }
                        var isDir = entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\');
                        var (target, err) = await files.EnsureFolderPathAsync(folderId, isDir ? segs : segs[..^1], actor);
                        if (err is not null) { results.Add(new { path = entry.FullName, outcome = "invalid", message = err }); continue; }
                        if (isDir) continue;
                        await using var s = entry.Open();
                        var r = await files.AddAsync(target, segs[^1], s, mode, actor, null, ct);
                        results.Add(new { path = entry.FullName, outcome = r.Outcome, fileId = r.File?.Id, message = r.Message });
                    }
                    return Results.Ok(new { results });
                }
            }
            finally
            {
                File.Delete(temp);
            }
        }).RequireAny(Permissions.FilesUpload).ImportsOn();

        // ---------- Export a folder (or everything) as a zip ----------
        g.MapGet("/export", async (Guid? folderId, TorqdDb db, IFileStore store, AuditTrail audit, CancellationToken ct) =>
        {
            Folder? root = null;
            if (folderId is { } fid && (root = await db.Folders.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fid, ct)) is null) return Results.NotFound();
            var folders = await db.Folders.AsNoTracking().ToListAsync(ct);
            var children = folders.ToLookup(f => f.ParentId);
            var temp = Path.GetTempFileName();
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Update))
            {
                async Task AddFolder(Guid? id, string prefix)
                {
                    var list = await db.Files.AsNoTracking().Where(f => f.FolderId == id && f.Scope == FileScope.Files && f.ArchivedAt == null).ToListAsync(ct);
                    foreach (var f in list)
                    {
                        var v = await db.FileVersions.AsNoTracking().FirstAsync(x => x.FileId == f.Id && x.Number == f.CurrentVersion, ct);
                        var entry = zip.CreateEntry(prefix + f.Name, CompressionLevel.Fastest);
                        entry.LastWriteTime = new DateTimeOffset(v.UploadedAt, TimeSpan.Zero);
                        await using var src = await store.OpenReadAsync(v.StorageKey, ct);
                        await using var dst = entry.Open();
                        await src.CopyToAsync(dst, ct);
                    }
                    foreach (var sub in children[id])
                    {
                        zip.CreateEntry(prefix + sub.Name + "/");
                        await AddFolder(sub.Id, prefix + sub.Name + "/");
                    }
                }
                await AddFolder(folderId, "");
            }
            await audit.RecordAsync("export", "folder", folderId?.ToString() ?? "all", $"Exported {(root?.Name ?? "all files")} as a zip");
            var stream = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
            return Results.File(stream, "application/zip", $"{root?.Name ?? "All files"}.zip");
        }).RequireAny(Permissions.FilesView);

        // ---------- One file ----------
        g.MapGet("/{id:guid}", async (Guid id, TorqdDb db, FileService files, DocumentApproval docs) =>
        {
            var f = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Scope == FileScope.Files && x.Id == id);
            if (f is null) return Results.NotFound();
            var versions = await db.FileVersions.AsNoTracking().Where(v => v.FileId == id).OrderByDescending(v => v.Number)
                .Select(v => new { v.Number, v.Size, v.UploadedAt, v.UploadedByName, v.Note, v.Sha256 }).ToListAsync();
            var trail = await files.BreadcrumbAsync(f.FolderId);
            return Results.Ok(new { file = FileDto(f, await docs.IsMasterFileAsync(f)), versions, breadcrumb = trail.Select(t => new { t.Id, t.Name }) });
        }).RequireAny(Permissions.FilesView, Permissions.EngView);

        g.MapPut("/{id:guid}", async (Guid id, FileUpdate req, TorqdDb db, FileService files, CurrentUser current, AuditTrail audit, DocumentApproval docs) =>
        {
            var f = await db.Files.FirstOrDefaultAsync(x => x.Scope == FileScope.Files && x.Id == id);
            if (f is null) return Results.NotFound();
            var me = await current.GetAsync();
            if (f.CheckedOutById is { } h && h != me!.Id && !await docs.IsMasterFileAsync(f)) return Validate.Problem($"{f.Name} is checked out by {f.CheckedOutByName}.", 409);
            if (req.FolderId is { } p && !await db.Folders.AnyAsync(x => x.Id == p)) return Results.NotFound();
            var err = FileNames.Problem(req.Name) ?? await files.NameClashAsync(req.FolderId, req.Name, exceptFile: id);
            if (err is not null) return Validate.Problem(err, err.Contains("already") ? 409 : 400);
            var was = f.Name;
            f.Name = req.Name;
            f.NameKey = FileNames.Key(req.Name);
            f.FolderId = req.FolderId;
            f.ContentType = FileNames.ContentType(req.Name);
            f.UpdatedAt = DateTime.UtcNow;
            f.UpdatedByName = me!.DisplayName;
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException e) when (FileService.IsUnique(e)) { return Validate.Problem("A file with that name is already here.", 409); }
            await audit.RecordAsync("edit", "file", id.ToString(), was == req.Name ? $"Moved {req.Name}" : $"Renamed {was} to {req.Name}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.FilesEdit);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, FileService files, CurrentUser current, DocumentApproval docs, CancellationToken ct) =>
        {
            var f = await db.Files.FirstOrDefaultAsync(x => x.Scope == FileScope.Files && x.Id == id, ct);
            if (f is null) return Results.NotFound();
            var me = await current.GetAsync();
            if (f.CheckedOutById is { } h && h != me!.Id && !await docs.IsMasterFileAsync(f, ct)) return Validate.Problem($"{f.Name} is checked out by {f.CheckedOutByName}.", 409);
            await files.DeleteFileAsync(f, ct);
            return Results.NoContent();
        }).RequireAny(Permissions.FilesDelete);

        // ---------- Archive and restore: kept with every version, hidden from the Explorer, search and folder exports ----------
        g.MapPost("/{id:guid}/archive", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit, DocumentApproval docs) =>
        {
            var f = await db.Files.FirstOrDefaultAsync(x => x.Scope == FileScope.Files && x.Id == id);
            if (f is null) return Results.NotFound();
            if (f.ArchivedAt is not null) return Validate.Problem("This file is already archived.", 409);
            if (f.CheckedOutById is not null && !await docs.IsMasterFileAsync(f)) return Validate.Problem($"{f.Name} is checked out by {f.CheckedOutByName}. Check it in first.", 409);
            var me = await current.GetAsync();
            f.ArchivedAt = DateTime.UtcNow; f.ArchivedByName = me?.DisplayName;
            // Share links stop working while a file is archived.
            await db.SaveChangesAsync();
            await audit.RecordAsync("archive", "file", id.ToString(), $"Archived {f.Name}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.FilesArchive);

        g.MapPost("/{id:guid}/restore", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var f = await db.Files.FirstOrDefaultAsync(x => x.Scope == FileScope.Files && x.Id == id);
            if (f is null) return Results.NotFound();
            if (f.ArchivedAt is null) return Validate.Problem("This file isn't archived.", 409);
            f.ArchivedAt = null; f.ArchivedByName = null;
            await db.SaveChangesAsync();
            await audit.RecordAsync("restore", "file", id.ToString(), $"Restored {f.Name}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.FilesArchive);

        // ---------- Versions and check-out ----------
        g.MapPost("/{id:guid}/versions", async (Guid id, HttpRequest request, TorqdDb db, FileService files, CurrentUser current, CancellationToken ct) =>
        {
            var f = await db.Files.FirstOrDefaultAsync(x => x.Scope == FileScope.Files && x.Id == id, ct);
            if (f is null) return Results.NotFound();
            if (!request.HasFormContentType) return Validate.Problem("Send the file as a form upload.");
            var form = await request.ReadFormAsync(ct);
            var up = form.Files.GetFile("file");
            if (up is null) return Validate.Problem("Choose a file.");
            await using var s = up.OpenReadStream();
            if (f.ArchivedAt is not null) return Validate.Problem("Restore the file before adding a version.", 409);
            var r = await files.AddVersionAsync(f, s, await ActorAsync(current), form["note"], ct);
            return r.Outcome == "versioned" ? Results.Ok(new { version = f.CurrentVersion }) : Validate.Problem(r.Message!, 409);
        }).RequireAny(Permissions.FilesUpload);

        g.MapPost("/{id:guid}/checkout", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var f = await db.Files.FirstOrDefaultAsync(x => x.Scope == FileScope.Files && x.Id == id);
            if (f is null) return Results.NotFound();
            var me = (await current.GetAsync())!;
            if (f.ArchivedAt is not null) return Validate.Problem("Restore the file before checking it out.", 409);
            if (f.CheckedOutById is { } h) return h == me.Id ? Results.Ok() : Validate.Problem($"Already checked out by {f.CheckedOutByName}.", 409);
            f.CheckedOutById = me.Id;
            f.CheckedOutByName = me.DisplayName;
            f.CheckedOutAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            await audit.RecordAsync("checkout", "file", id.ToString(), $"Checked out {f.Name}");
            return Results.Ok();
        }).RequireAny(Permissions.FilesUpload);

        g.MapPost("/{id:guid}/checkin", async (Guid id, HttpRequest request, TorqdDb db, FileService files, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            var f = await db.Files.FirstOrDefaultAsync(x => x.Scope == FileScope.Files && x.Id == id, ct);
            if (f is null) return Results.NotFound();
            var me = (await current.GetAsync())!;
            if (f.CheckedOutById != me.Id) return Validate.Problem("Only the person who checked this file out can check it in.", 409);
            if (request.HasFormContentType)
            {
                var form = await request.ReadFormAsync(ct);
                if (form.Files.GetFile("file") is { } up)
                {
                    await using var s = up.OpenReadStream();
                    var r = await files.AddVersionAsync(f, s, await ActorAsync(current), form["note"], ct);
                    if (r.Outcome != "versioned") return Validate.Problem(r.Message!, 409);
                }
            }
            f.CheckedOutById = null;
            f.CheckedOutByName = null;
            f.CheckedOutAt = null;
            await db.SaveChangesAsync(ct);
            await audit.RecordAsync("checkin", "file", id.ToString(), $"Checked in {f.Name}");
            return Results.Ok(new { version = f.CurrentVersion });
        }).RequireAny(Permissions.FilesUpload);

        g.MapPost("/{id:guid}/undo-checkout", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var f = await db.Files.FirstOrDefaultAsync(x => x.Scope == FileScope.Files && x.Id == id);
            if (f is null) return Results.NotFound();
            var me = (await current.GetAsync())!;
            if (f.CheckedOutById is null) return Results.Ok();
            if (f.CheckedOutById != me.Id && !await current.HasAsync(Permissions.FilesRelease))
                return Validate.Problem("Only the person who checked this file out, or someone allowed to release check-outs, can undo it.", 403);
            var holder = f.CheckedOutByName;
            f.CheckedOutById = null;
            f.CheckedOutByName = null;
            f.CheckedOutAt = null;
            await db.SaveChangesAsync();
            await audit.RecordAsync("checkin", "file", id.ToString(), $"Released the check-out on {f.Name} held by {holder}");
            return Results.Ok();
        }).RequireAny(Permissions.FilesUpload, Permissions.FilesRelease);

        // ---------- Download, inline view and preview ----------
        g.MapGet("/{id:guid}/download", async (Guid id, int? v, TorqdDb db, IFileStore store, CancellationToken ct) =>
        {
            var (f, ver) = await FindAsync(db, id, v, ct);
            if (f is null || ver is null) return Results.NotFound();
            return Results.File(await store.OpenReadAsync(ver.StorageKey, ct), f.ContentType, f.Name);
        }).RequireAny(Permissions.FilesView, Permissions.EngView);

        g.MapGet("/{id:guid}/inline", async (Guid id, int? v, TorqdDb db, IFileStore store, HttpResponse response, CancellationToken ct) =>
        {
            var (f, ver) = await FindAsync(db, id, v, ct);
            if (f is null || ver is null) return Results.NotFound();
            if (!FileNames.Inline(f.Name)) return Validate.Problem("This type opens by download.", 415);
            var cd = new ContentDispositionHeaderValue("inline");
            cd.SetHttpFileName(f.Name);
            response.Headers.ContentDisposition = cd.ToString();
            response.Headers.XContentTypeOptions = "nosniff";
            return Results.Stream(await store.OpenReadAsync(ver.StorageKey, ct), f.ContentType);
        }).RequireAny(Permissions.FilesView, Permissions.EngView);

        g.MapGet("/{id:guid}/preview", async (Guid id, int? v, TorqdDb db, IFileStore store, CancellationToken ct) =>
        {
            var (f, ver) = await FindAsync(db, id, v, ct);
            if (f is null || ver is null) return Results.NotFound();
            var ext = FileNames.Extension(f.Name);
            if (FileNames.Inline(f.Name)) return Results.Ok(new { kind = ext == "pdf" ? "pdf" : "image" });
            if (ext is not ("csv" or "xlsx" or "xlsm" or "docx" or "docm" or "txt")) return Results.Ok(new { kind = "none" });
            if (ver.Size > Previews.MaxBytes) return Results.Ok(new { kind = "tooLarge" });
            try
            {
                await using var src = await store.OpenReadAsync(ver.StorageKey, ct);
                var ms = new MemoryStream();
                await src.CopyToAsync(ms, ct);
                ms.Position = 0;
                return ext switch
                {
                    "csv" => Results.Ok(new { kind = "table", sheets = Previews.Csv(ms) }),
                    "xlsx" or "xlsm" => Results.Ok(new { kind = "table", sheets = Previews.Excel(ms) }),
                    "txt" => Results.Ok(new { kind = "text", paragraphs = new StreamReader(ms).ReadToEnd().Split('\n').Take(2000) }),
                    _ => Results.Ok(new { kind = "text", paragraphs = Previews.Word(ms) }),
                };
            }
            catch
            {
                return Results.Ok(new { kind = "error" });
            }
        }).RequireAny(Permissions.FilesView, Permissions.EngView);
    }

    public static async Task<Actor> ActorAsync(CurrentUser current)
    {
        var u = await current.GetAsync();
        return new Actor(u?.Id, u?.DisplayName);
    }

    private static async Task<(StoredFile?, FileVersion?)> FindAsync(TorqdDb db, Guid id, int? v, CancellationToken ct)
    {
        var f = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Scope == FileScope.Files && x.Id == id, ct);
        if (f is null) return (null, null);
        var n = v ?? f.CurrentVersion;
        return (f, await db.FileVersions.AsNoTracking().FirstOrDefaultAsync(x => x.FileId == id && x.Number == n, ct));
    }

    private static Guid? ParseGuid(string? s) => Guid.TryParse(s, out var g) ? g : null;

    public static object FileDto(StoredFile f, bool isMasterFile = false) => new
    {
        f.Id, f.FolderId, f.Name, f.ContentType, f.Size, version = f.CurrentVersion, f.CheckedOutById, f.CheckedOutByName, f.CheckedOutAt,
        f.CreatedAt, f.CreatedByName, f.UpdatedAt, f.UpdatedByName, extension = FileNames.Extension(f.Name), inline = FileNames.Inline(f.Name),
        f.ArchivedAt, f.ArchivedByName, isMasterFile, locked = f.LockedAt != null,
    };
}
