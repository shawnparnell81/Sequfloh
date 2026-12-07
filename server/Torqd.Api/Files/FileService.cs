using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Engineering;
using Torqd.Api.Services;

namespace Torqd.Api.Files;

public record Actor(Guid? Id, string? Name);
public enum AddMode { New, Version }

/// <summary>Outcome of adding a file: created, versioned, conflict (same name already there), locked (checked out by someone else) or invalid.</summary>
public record AddResult(string Outcome, StoredFile? File = null, string? Message = null);

public class FileService(TorqdDb db, IFileStore store, AuditTrail audit, DocumentApproval approvals)
{
    public async Task<string?> NameClashAsync(Guid? parentId, string name, Guid? exceptFolder = null, Guid? exceptFile = null)
    {
        var key = FileNames.Key(name);
        if (await db.Folders.AnyAsync(f => f.ParentId == parentId && f.NameKey == key && f.Id != exceptFolder))
            return "A folder with that name is already here.";
        if (await db.Files.AnyAsync(f => f.FolderId == parentId && f.Scope == FileScope.Files && f.NameKey == key && f.Id != exceptFile))
            return await db.Files.AnyAsync(f => f.FolderId == parentId && f.Scope == FileScope.Files && f.NameKey == key && f.Id != exceptFile && f.ArchivedAt != null)
                ? "An archived file with that name is here. Restore it, or pick another name."
                : "A file with that name is already here.";
        return null;
    }

    public async Task<(Folder? folder, string? error)> CreateFolderAsync(Guid? parentId, string name, Actor actor)
    {
        var err = FileNames.Problem(name) ?? await NameClashAsync(parentId, name);
        if (err is not null) return (null, err);
        var f = new Folder { ParentId = parentId, Name = name, NameKey = FileNames.Key(name), CreatedByName = actor.Name };
        db.Folders.Add(f);
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException e) when (IsUnique(e)) { db.Entry(f).State = EntityState.Detached; return (null, "Something with that name is already here."); }
        await audit.RecordAsync("create", "folder", f.Id.ToString(), $"Created folder {name}");
        return (f, null);
    }

    /// <summary>Finds or creates each folder along a relative path, using the names exactly as they came.</summary>
    public async Task<(Guid? id, string? error)> EnsureFolderPathAsync(Guid? parentId, IEnumerable<string> segments, Actor actor)
    {
        var current = parentId;
        foreach (var seg in segments)
        {
            var problem = FileNames.Problem(seg);
            if (problem is not null) return (null, $"\"{seg}\": {problem}");
            var key = FileNames.Key(seg);
            var existing = await db.Folders.FirstOrDefaultAsync(f => f.ParentId == current && f.NameKey == key);
            if (existing is not null) { current = existing.Id; continue; }
            var (created, err) = await CreateFolderAsync(current, seg, actor);
            if (created is null) return (null, $"\"{seg}\": {err}");
            current = created.Id;
        }
        return (current, null);
    }

    public async Task<AddResult> AddAsync(Guid? folderId, string name, Stream content, AddMode mode, Actor actor, string? note, CancellationToken ct)
    {
        var problem = FileNames.Problem(name);
        if (problem is not null) return new("invalid", Message: problem);
        var key = FileNames.Key(name);
        var existing = await db.Files.FirstOrDefaultAsync(f => f.FolderId == folderId && f.Scope == FileScope.Files && f.NameKey == key, ct);
        if (existing is { ArchivedAt: not null })
            return new("conflict", existing, "An archived file with that name is here. Restore it first, or pick another name.");
        if (existing is not null)
            return mode == AddMode.Version
                ? await AddVersionAsync(existing, content, actor, note, ct)
                : new("conflict", existing, "A file with that name is already here.");
        if (await db.Folders.AnyAsync(f => f.ParentId == folderId && f.NameKey == key, ct))
            return new("invalid", Message: "A folder with that name is already here.");

        var stored = await StoreAsync(content, FileNames.ContentType(name), ct);
        var file = new StoredFile
        {
            FolderId = folderId, Name = name, NameKey = key, ContentType = FileNames.ContentType(name), Size = stored.Size,
            CurrentVersion = 1, CreatedByName = actor.Name, UpdatedByName = actor.Name,
        };
        file.Versions.Add(NewVersion(file.Id, 1, stored, actor, note));
        db.Files.Add(file);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException e) when (IsUnique(e))
        {
            db.Entry(file).State = EntityState.Detached;
            await SafeDeleteAsync(stored.Key);
            return new("conflict", null, "A file with that name is already here.");
        }
        await audit.RecordAsync("create", "file", file.Id.ToString(), $"Uploaded {name}");
        return new("created", file);
    }

    /// <summary>Adds a file to a work order (a filled form or an attachment), under the name it came with.</summary>
    public Task<AddResult> AddToWorkOrderAsync(Guid workOrderId, string name, Stream content, Actor actor, string? note, CancellationToken ct) =>
        AddOwnedAsync(FileScope.WorkOrder, workOrderId, workOrderId, name, content, actor, note, ct);

    /// <summary>Adds a file that belongs to something (a work order, a blank form, a filled form) rather than an Explorer folder. Same exact-name rules.</summary>
    public async Task<AddResult> AddOwnedAsync(string scope, Guid ownerId, Guid? workOrderId, string name, Stream content, Actor actor, string? note, CancellationToken ct)
    {
        var problem = FileNames.Problem(name);
        if (problem is not null) return new("invalid", Message: problem);
        var key = FileNames.Key(name);
        var existing = await db.Files.FirstOrDefaultAsync(f => f.Scope == scope && f.OwnerId == ownerId && f.NameKey == key, ct);
        if (existing is not null) return new("conflict", existing, scope == FileScope.WorkOrder ? "This order already has a file with that name." : "A file with that name is already here.");
        var stored = await StoreAsync(content, FileNames.ContentType(name), ct);
        var file = new StoredFile
        {
            Scope = scope, OwnerId = ownerId, WorkOrderId = workOrderId, Name = name, NameKey = key, ContentType = FileNames.ContentType(name), Size = stored.Size,
            CurrentVersion = 1, CreatedByName = actor.Name, UpdatedByName = actor.Name,
        };
        file.Versions.Add(NewVersion(file.Id, 1, stored, actor, note));
        db.Files.Add(file);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException e) when (IsUnique(e))
        {
            db.Entry(file).State = EntityState.Detached;
            await SafeDeleteAsync(stored.Key);
            return new("conflict", null, "This order already has a file with that name.");
        }
        return new("created", file);
    }

    public async Task<AddResult> AddVersionAsync(StoredFile file, Stream content, Actor actor, string? note, CancellationToken ct)
    {
        if (file.CheckedOutById is { } holder && holder != actor.Id && !await approvals.IsMasterFileAsync(file, ct))
            return new("locked", file, $"{file.Name} is checked out by {file.CheckedOutByName}.");
        var stored = await StoreAsync(content, file.ContentType, ct);
        var next = (await db.FileVersions.Where(v => v.FileId == file.Id).MaxAsync(v => (int?)v.Number, ct) ?? 0) + 1;
        db.FileVersions.Add(NewVersion(file.Id, next, stored, actor, note));
        file.CurrentVersion = next;
        file.Size = stored.Size;
        file.UpdatedAt = DateTime.UtcNow;
        file.UpdatedByName = actor.Name;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException e) when (IsUnique(e))
        {
            await SafeDeleteAsync(stored.Key);
            return new("locked", file, "Someone else saved a version at the same moment. Try again.");
        }
        await audit.RecordAsync("edit", "file", file.Id.ToString(), $"Added version {next} of {file.Name}");
        await approvals.NoteSavedAsync(file, actor, ct);
        return new("versioned", file);
    }

    /// <summary>
    /// Saves an edit into the file's current version without adding a version or changing its number. Used for master files and Procedures files, which are edited
    /// directly. Who saved and when is kept on the version and in the audit trail. No check-out is needed, and a check-out held by someone else doesn't block it.
    /// </summary>
    public async Task<AddResult> SaveInPlaceAsync(StoredFile file, Stream content, Actor actor, bool endOfSession, CancellationToken ct)
    {
        var current = await db.FileVersions.FirstOrDefaultAsync(v => v.FileId == file.Id && v.Number == file.CurrentVersion, ct);
        if (current is null) return new("invalid", file, "The file's current version wasn't found.");
        var oldKey = current.StorageKey;
        var stored = await StoreAsync(content, file.ContentType, ct);
        current.StorageKey = stored.Key;
        current.Size = stored.Size;
        current.Sha256 = stored.Sha;
        current.UploadedAt = DateTime.UtcNow;
        current.UploadedById = actor.Id;
        current.UploadedByName = actor.Name;
        current.Note = "Saved in place";
        file.Size = stored.Size;
        file.UpdatedAt = DateTime.UtcNow;
        file.UpdatedByName = actor.Name;
        if (endOfSession) file.EditorRev++;
        try { await db.SaveChangesAsync(ct); }
        catch
        {
            await SafeDeleteAsync(stored.Key);
            throw;
        }
        await SafeDeleteAsync(oldKey);
        await audit.RecordAsync("edit", "file", file.Id.ToString(), $"Saved {file.Name} (version {file.CurrentVersion}, not changed)");
        await approvals.NoteSavedAsync(file, actor, ct);
        return new("saved", file);
    }

    /// <summary>Starts a fresh editor session key after the last person closes, so the next open gets the latest saved content. Does not change the version number.</summary>
    public async Task EndEditorSessionAsync(StoredFile file, CancellationToken ct)
    {
        file.EditorRev++;
        await db.SaveChangesAsync(ct);
    }

    public async Task<List<Guid>> DescendantFolderIdsAsync(Guid rootId)
    {
        var all = new List<Guid> { rootId };
        var frontier = new List<Guid> { rootId };
        while (frontier.Count > 0)
        {
            var next = await db.Folders.Where(f => f.ParentId != null && frontier.Contains(f.ParentId.Value)).Select(f => f.Id).ToListAsync();
            all.AddRange(next);
            frontier = next;
        }
        return all;
    }

    public async Task DeleteFileAsync(StoredFile file, CancellationToken ct)
    {
        var keys = await db.FileVersions.Where(v => v.FileId == file.Id).Select(v => v.StorageKey).ToListAsync(ct);
        db.Files.Remove(file);
        await db.SaveChangesAsync(ct);
        foreach (var k in keys) await SafeDeleteAsync(k);
        await audit.RecordAsync("delete", "file", file.Id.ToString(), $"Deleted {file.Name}");
    }

    /// <summary>Deletes a folder and everything in it. Refuses when anything inside is checked out by someone else.</summary>
    public async Task<string?> DeleteFolderAsync(Folder folder, Actor actor, CancellationToken ct)
    {
        var ids = await DescendantFolderIdsAsync(folder.Id);
        var locked = await db.Files.Where(f => f.FolderId != null && ids.Contains(f.FolderId.Value) && f.CheckedOutById != null && f.CheckedOutById != actor.Id)
            .Select(f => f.Name).FirstOrDefaultAsync(ct);
        if (locked is not null) return $"{locked} is checked out by someone else, so this folder can't be deleted yet.";

        if (await db.Files.AnyAsync(f => f.FolderId != null && ids.Contains(f.FolderId.Value) && f.LockedAt != null, ct))
            return "This folder holds a completed record, which is locked, so the folder can't be deleted.";
        var keys = await db.FileVersions.Where(v => db.Files.Any(f => f.Id == v.FileId && f.FolderId != null && ids.Contains(f.FolderId.Value)))
            .Select(v => v.StorageKey).ToListAsync(ct);
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await db.Files.Where(f => f.FolderId != null && ids.Contains(f.FolderId.Value)).ExecuteDeleteAsync(ct);
            // deepest folders first so no folder is removed while it still has children
            for (var i = ids.Count - 1; i >= 0; i--)
                await db.Folders.Where(f => f.Id == ids[i]).ExecuteDeleteAsync(ct);
            await tx.CommitAsync(ct);
        }
        foreach (var k in keys) await SafeDeleteAsync(k);
        await audit.RecordAsync("delete", "folder", folder.Id.ToString(), $"Deleted folder {folder.Name} and everything in it");
        return null;
    }

    public async Task<List<Folder>> BreadcrumbAsync(Guid? folderId)
    {
        var trail = new List<Folder>();
        var guard = 0;
        while (folderId is { } id && guard++ < 200)
        {
            var f = await db.Folders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (f is null) break;
            trail.Insert(0, f);
            folderId = f.ParentId;
        }
        return trail;
    }

    private static FileVersion NewVersion(Guid fileId, int number, (string Key, long Size, string Sha) s, Actor actor, string? note) => new()
    {
        FileId = fileId, Number = number, StorageKey = s.Key, Size = s.Size, Sha256 = s.Sha,
        ContentType = "application/octet-stream", UploadedById = actor.Id, UploadedByName = actor.Name,
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(note.Trim().Length, 400)],
    };

    private async Task<(string Key, long Size, string Sha)> StoreAsync(Stream content, string contentType, CancellationToken ct)
    {
        var temp = Path.GetTempFileName();
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long size = 0;
            await using (var t = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
            {
                var buffer = new byte[81920];
                int n;
                while ((n = await content.ReadAsync(buffer, ct)) > 0)
                {
                    hash.AppendData(buffer, 0, n);
                    await t.WriteAsync(buffer.AsMemory(0, n), ct);
                    size += n;
                }
            }
            var key = StorageKeys.New();
            await using (var r = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true))
                await store.PutAsync(key, r, contentType, ct);
            return (key, size, Convert.ToHexStringLower(hash.GetHashAndReset()));
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private async Task SafeDeleteAsync(string key)
    {
        try { await store.DeleteAsync(key, CancellationToken.None); } catch { /* the database no longer points at it */ }
    }

    public static bool IsUnique(DbUpdateException e) => e.InnerException is PostgresException { SqlState: "23505" };
}
