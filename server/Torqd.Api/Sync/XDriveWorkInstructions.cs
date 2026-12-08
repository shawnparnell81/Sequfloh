using Microsoft.EntityFrameworkCore;
using Torqd.Api.Domain;
using Torqd.Api.Files;

namespace Torqd.Api.Sync;

public partial class XDriveSync
{
    /// <summary>X: folders under ISO Compliance Documents / 02_Procedures whose files also belong on the Work instructions page, in folders of these names.</summary>
    public static readonly string[] WorkInstructionFolderNames = ["tst _work_instructions", "rpn_work_instructions", "test_methods"];

    public static bool IsWorkInstructionPath(string[] segs) =>
        segs.Length >= 4
        && FileNames.Key(segs[0]) == "iso compliance documents"
        && FileNames.Key(segs[1]) == "02_procedures"
        && WorkInstructionFolderNames.Contains(FileNames.Key(segs[2]));

    /// <summary>A folder path (no file name) under one of the three work-instruction folders.</summary>
    public static bool IsWorkInstructionFolderPath(string[] segs) =>
        segs.Length >= 3
        && FileNames.Key(segs[0]) == "iso compliance documents"
        && FileNames.Key(segs[1]) == "02_procedures"
        && WorkInstructionFolderNames.Contains(FileNames.Key(segs[2]));

    private sealed record WiDecision(string Action, string? Message, Guid? Id, string? AppSha);

    private sealed class WiSnap
    {
        public Guid Id { get; init; }
        public string NumberKey { get; init; } = "";
        public string Status { get; init; } = "";
        public Guid? FolderId { get; init; }
        public string FileName { get; init; } = "";
        public long Size { get; init; }
        public string StorageKey { get; init; } = "";
        public DateTime RevCreated { get; init; }
    }

    private List<WiSnap>? _wiSnaps;
    private Dictionary<Guid, (Guid? ParentId, string NameKey)>? _wiFolderById;

    private static string? JoinNote(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a)) return string.IsNullOrWhiteSpace(b) ? null : b;
        if (string.IsNullOrWhiteSpace(b) || a.Contains(b, StringComparison.Ordinal)) return a;
        return a + " " + b;
    }

    private async Task<List<WiSnap>> WiSnapsAsync(CancellationToken ct)
    {
        if (_wiSnaps is not null) return _wiSnaps;
        var wis = await db.WorkInstructions.AsNoTracking()
            .Select(w => new { w.Id, w.NumberKey, w.Status, w.FolderId }).ToListAsync(ct);
        var ids = wis.Select(w => w.Id).ToList();
        var revs = ids.Count == 0 ? [] : await db.WorkInstructionRevisions.AsNoTracking()
            .Where(r => ids.Contains(r.WorkInstructionId))
            .Select(r => new { r.WorkInstructionId, r.Seq, r.FileName, r.Size, r.StorageKey, r.CreatedAt }).ToListAsync(ct);
        var latest = revs.GroupBy(r => r.WorkInstructionId).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.Seq).First());
        _wiSnaps = wis.Select(w =>
        {
            latest.TryGetValue(w.Id, out var rev);
            return new WiSnap
            {
                Id = w.Id, NumberKey = w.NumberKey, Status = w.Status, FolderId = w.FolderId,
                FileName = rev?.FileName ?? "", Size = rev?.Size ?? 0, StorageKey = rev?.StorageKey ?? "", RevCreated = rev?.CreatedAt ?? DateTime.MinValue,
            };
        }).ToList();
        return _wiSnaps;
    }

    private async Task<string> WiFolderPathAsync(Guid? id, CancellationToken ct)
    {
        _wiFolderById ??= (await db.WorkInstructionFolders.AsNoTracking()
            .Select(f => new { f.Id, f.ParentId, f.NameKey }).ToListAsync(ct))
            .ToDictionary(f => f.Id, f => (f.ParentId, f.NameKey));
        var parts = new List<string>();
        var guard = 0;
        while (id is Guid g && guard++ < 50 && _wiFolderById.TryGetValue(g, out var f))
        {
            parts.Insert(0, f.NameKey);
            id = f.ParentId;
        }
        return string.Join('/', parts);
    }

    /// <summary>
    /// What to do with the Work instructions copy. Does not write. send-new and send-update mean the laptop should send the bytes.
    /// An existing work instruction is matched by its number or its current file name, in the same folder. Nothing is moved.
    /// </summary>
    private async Task<WiDecision> DecideWorkInstructionAsync(SyncCheckItem item, string[] segs, CancellationToken ct)
    {
        var stem = FileNames.Stem(segs[^1]).Trim();
        if (stem.Length is 0 or > 100)
            return new("error", "The file name can't be used as a work instruction number (1 to 100 characters). It stays in Files only.", null, null);
        var numberKey = stem.ToLowerInvariant();
        var fileKey = FileNames.Key(segs[^1]);
        var expect = string.Join('/', segs[2..^1].Select(FileNames.Key));
        var snaps = await WiSnapsAsync(ct);
        var inFolder = new List<WiSnap>();
        foreach (var w in snaps)
            if (await WiFolderPathAsync(w.FolderId, ct) == expect) inFolder.Add(w);
        var match = inFolder.FirstOrDefault(w => w.NumberKey == numberKey) ?? inFolder.FirstOrDefault(w => w.FileName.Length > 0 && FileNames.Key(w.FileName) == fileKey);
        if (match is null)
        {
            if (snaps.Any(w => w.NumberKey == numberKey))
                return new("review", "A work instruction with this number is already in the app in another folder, so it wasn't added again or moved.", null, null);
            return new("send-new", "The Work instructions copy will be added. Its number and title are the file name without the extension, and the revision is left blank.", null, null);
        }
        if (match.Status == WiStatus.Archived)
            return new("review", "This work instruction is archived, so the sync leaves it alone.", match.Id, null);
        var rec = await db.XDriveItems.AsNoTracking().FirstOrDefaultAsync(x => x.Target == SyncTarget.WorkInstructions && x.PathKey == PathKey(segs), ct);
        if (rec is not null && rec.RecordId == match.Id && rec.LastSize == item.Size && SameTime(rec.LastModified, item.Modified) && rec.LastOutcome is "added" or "updated" or "unchanged")
            return new("unchanged", null, match.Id, rec.AppSha);
        var sha = item.Sha256?.Trim().ToLowerInvariant();
        // No hash yet (the file was recognized by its size and time). Ask for the bytes once so the work instruction copy can be compared.
        if (string.IsNullOrEmpty(sha))
            return new("send-update", "The Work instructions copy will be brought into line with the X: drive. The number, title, revision and status stay as they are.", match.Id, null);
        if (sha is not null && rec is not null && rec.RecordId == match.Id && rec.LastSha == sha)
            return new("unchanged", "The X: copy hasn't changed since the last sync.", match.Id, rec.AppSha);
        string? current = null;
        if (match.StorageKey.Length > 0)
        {
            try { current = await HashStoredAsync(match.StorageKey, ct); }
            catch (Exception e) when (e is not OperationCanceledException) { return new("error", Short(e.Message), match.Id, null); }
        }
        if (current is not null && current == sha)
            return new("unchanged", null, match.Id, current);
        if (rec is not null && rec.RecordId == match.Id && rec.AppSha is not null)
            return current != rec.AppSha
                ? new("conflict", "Changed in the app since the last sync and changed on the X: drive too, so the work instruction was not overwritten.", match.Id, null)
                : new("send-update", "The Work instructions copy will be updated from the X: drive. The number, title, revision and status stay as they are.", match.Id, null);
        if (item.Modified > match.RevCreated)
            return new("send-update", "The Work instructions copy will be updated from the X: drive. The number, title, revision and status stay as they are.", match.Id, null);
        return new("conflict", "The work instruction in the app is different and newer than the X: copy, so it wasn't overwritten.", match.Id, null);
    }

    private async Task<string> HashStoredAsync(string storageKey, CancellationToken ct)
    {
        await using var s = await store.OpenReadAsync(storageKey, ct);
        return Convert.ToHexStringLower(await System.Security.Cryptography.SHA256.HashDataAsync(s, ct));
    }

    private async Task<(string Outcome, string? Message, Guid? Id)> ApplyWorkInstructionAsync(SyncCheckItem item, string[] segs, IFormFile upload, CancellationToken ct)
    {
        _wiSnaps = null;
        _wiFolderById = null;
        var d = await DecideWorkInstructionAsync(item, segs, ct);
        (string Outcome, string? Message, Guid? Id) r = d.Action switch
        {
            "send-new" => await CreateWorkInstructionAsync(item, segs, upload, ct),
            "send-update" => await ReplaceWorkInstructionFileAsync(d.Id!.Value, upload, ct),
            _ => (d.Action, d.Message, d.Id),
        };
        var synced = r.Outcome is "added" or "updated" or "unchanged";
        await RememberAsync(item with { Target = SyncTarget.WorkInstructions }, segs, r.Outcome, r.Message, r.Id, synced ? item.Sha256 : d.AppSha, synced ? upload.Length : null, synced, ct);
        return r;
    }

    private async Task<(string Outcome, string? Message, Guid? Id)> CreateWorkInstructionAsync(SyncCheckItem item, string[] segs, IFormFile upload, CancellationToken ct)
    {
        var stem = FileNames.Stem(segs[^1]).Trim();
        var numberKey = stem.ToLowerInvariant();
        if (await db.WorkInstructions.AnyAsync(x => x.NumberKey == numberKey, ct))
            return ("review", "A work instruction with this number is already in the app, so it wasn't added again.", null);
        var (folderId, err) = await EnsureWorkInstructionFoldersAsync(segs[2..^1], ct);
        if (err is not null) return ("error", err, null);
        var name = segs[^1];
        var storageKey = StorageKeys.New();
        await using (var s = upload.OpenReadStream()) await store.PutAsync(storageKey, s, FileNames.ContentType(name), ct);
        var w = new WorkInstruction
        {
            Number = stem, NumberKey = numberKey, Title = stem, FolderId = folderId, Status = WiStatus.Draft,
            CreatedByName = XDriveKeys.ActorName, UpdatedByName = XDriveKeys.ActorName,
        };
        w.Revisions.Add(new WorkInstructionRevision
        {
            Seq = 1, Revision = "", FileName = name, StorageKey = storageKey, ContentType = FileNames.ContentType(name), Size = upload.Length,
            CreatedByName = XDriveKeys.ActorName, Note = "From the X: drive",
        });
        db.WorkInstructions.Add(w);
        await db.SaveChangesAsync(ct);
        await audit.RecordAsync("create", "work-instruction", w.Id.ToString(), $"Added work instruction {w.Number} from the X: drive");
        _wiSnaps = null;
        return ("added", "Also added to Work instructions. The revision is blank.", w.Id);
    }

    /// <summary>Replaces the current revision's bytes only. The number, title, revision, status, file name and folder stay as they are.</summary>
    private async Task<(string Outcome, string? Message, Guid? Id)> ReplaceWorkInstructionFileAsync(Guid id, IFormFile upload, CancellationToken ct)
    {
        var w = await db.WorkInstructions.FirstOrDefaultAsync(x => x.Id == id, ct);
        var rev = await db.WorkInstructionRevisions.Where(r => r.WorkInstructionId == id).OrderByDescending(r => r.Seq).FirstOrDefaultAsync(ct);
        if (w is null || rev is null) return ("error", "The work instruction's file wasn't found.", id);
        if (w.Status == WiStatus.Archived) return ("review", "This work instruction is archived, so the sync leaves it alone.", id);
        var oldKey = rev.StorageKey;
        var storageKey = StorageKeys.New();
        await using (var s = upload.OpenReadStream()) await store.PutAsync(storageKey, s, FileNames.ContentType(rev.FileName), ct);
        rev.StorageKey = storageKey;
        rev.Size = upload.Length;
        rev.ContentType = FileNames.ContentType(rev.FileName);
        w.UpdatedAt = DateTime.UtcNow;
        w.UpdatedByName = XDriveKeys.ActorName;
        await db.SaveChangesAsync(ct);
        if (oldKey != storageKey) { try { await store.DeleteAsync(oldKey, ct); } catch { /* the new file is saved; a leftover old copy is harmless */ } }
        await audit.RecordAsync("edit", "work-instruction", w.Id.ToString(), $"Updated the file of work instruction {w.Number} from the X: drive. The number, title, revision and status were not changed.");
        _wiSnaps = null;
        return ("updated", "Updated the Work instructions copy. The number, title, revision and status were not changed.", w.Id);
    }

    /// <summary>Finds or creates each work-instruction folder along the path, using the X: names exactly. An existing folder is not renamed.</summary>
    private async Task<(Guid? Id, string? Error)> EnsureWorkInstructionFoldersAsync(string[] segs, CancellationToken ct)
    {
        Guid? current = null;
        foreach (var seg in segs)
        {
            if (FileNames.Problem(seg) is { } problem) return (null, $"\"{seg}\": {problem}");
            var key = FileNames.Key(seg);
            var existing = await db.WorkInstructionFolders.Where(f => f.ParentId == current && f.NameKey == key).Select(f => (Guid?)f.Id).FirstOrDefaultAsync(ct);
            if (existing is { } id) { current = id; continue; }
            var folder = new WorkInstructionFolder { ParentId = current, Name = seg, NameKey = key, CreatedByName = XDriveKeys.ActorName };
            db.WorkInstructionFolders.Add(folder);
            await db.SaveChangesAsync(ct);
            await audit.RecordAsync("create", "work-instruction-folder", folder.Id.ToString(), $"Created work instruction folder {seg} from the X: drive");
            current = folder.Id;
        }
        _wiFolderById = null;
        return (current, null);
    }
}
