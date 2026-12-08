using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Engineering;
using Torqd.Api.Files;
using Torqd.Api.Services;

namespace Torqd.Api.Sync;

public record SyncCheckItem(string Target, string Path, long Size, DateTime Modified, string? Sha256);
public record SyncFolderItem(string Target, string Path);
public record SyncFoldersRequest(Guid RunId, string? Kind, string? Computer, bool DryRun, List<SyncFolderItem>? Folders);
public record SyncCheckRequest(Guid RunId, string? Kind, string? Computer, bool DryRun, List<SyncCheckItem>? Items);
public record SyncProblem(string Path, string Message);
public record SyncRunEnd(int Scanned, List<SyncProblem>? Errors);
public record XDriveSettingsSave(bool Enabled);

/// <summary>
/// What the sync should do with one X: drive path. new and update mean "send the file"; need-hash means "the size matches, send its hash";
/// the rest are final: unchanged, skipped (quietly left out), conflict, locked, review (a person has to look) and error.
/// </summary>
public record SyncDecision(string Action, string? Message = null)
{
    public StoredFile? File { get; init; }
    public Drawing? Drawing { get; init; }
    public bool SavesInPlace { get; init; }
    /// <summary>Set when the two copies were found identical: the app copy's content, kept as the baseline for spotting later edits in the app.</summary>
    public string? AppSha { get; init; }
    public static bool Flagged(string outcome) => outcome is "conflict" or "locked" or "review" or "error";
}

public static class XDriveKeys
{
    public const string Enabled = "xdrive.enabled";
    public const string KeyHash = "xdrive.keyHash";
    public const string KeyMadeAt = "xdrive.keyMadeAt";
    public const string KeyMadeBy = "xdrive.keyMadeBy";
    public const string ActorName = "X: Drive sync";
    public const int MaxBatch = 500;

    public static string Hash(string key) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
    public static string NewKey() => "xds_" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>
/// One-way sync from the company X: drive into the app. Paths keep their exact names: the File Room tree and the drawing folders were built
/// to match the X: drive, so a path is found by walking those folders by name (ignoring case only). Nothing is ever deleted, renamed or renumbered,
/// no revision is ever added on its own, a locked Validation or Development form is never overwritten, and a copy changed in the app since the
/// last sync is flagged instead of overwritten. Pictures, CAD files, backup and batch files, packed archives, videos, program files, the
/// CTW Automation folder, the Suspension Calculator folder and the 3D Scans drawing folder are refused here as well as on the laptop, so an
/// older copy of the sync program cannot upload them. Every change is recorded in the change history as "X: Drive sync".
/// </summary>
public partial class XDriveSync(TorqdDb db, FileService files, DocumentApproval docs, IFileStore store, AuditTrail audit, IServiceProvider services)
{
    public static readonly Actor SyncActor = new(null, XDriveKeys.ActorName);

    private Dictionary<(Guid?, string), Guid>? _folders;
    private Dictionary<(Guid?, string), Guid>? _drawingFolders;
    /// <summary>Paths in the current /check batch, so a second Fuel Pump PDF that differs only by invisible characters can be left out.</summary>
    private HashSet<string>? _batchPaths;

    // Fuel Pump drawings: only the ALL folder is in the app, as with the drawings import.
    private static readonly HashSet<string> FuelPumpLeftOut = ["oreilly's", "o'reilly's", "oreillys", "o'reilly", "oreilly", "napa", "bobcat"];

    /// <summary>
    /// File Room folders the sync may create, matched ignoring case. The laptop sends only the IncludeFolders lines.
    /// Anything else is refused and named in the sync log, so a misspelled folder is reported and not created.
    /// Part drawings is not in this list: it syncs to the Drawings page. The NAPA folder is accepted with Engineering spelled either way.
    /// CTW Automation and Suspension Calculator stay on this list so a misspelled name is still reported as that folder, and
    /// <see cref="XDriveLimits"/> leaves both of them out until that limit is taken off.
    /// </summary>
    public static readonly string[] IncludedFileFolders =
    [
        "iso compliance documents",
        "ctw automation",
        "development documents",
        "dma standards",
        "eng printer scans",
        "form",
        "incoming inspection",
        "j project",
        "napa air suspension enginerring proof",
        "napa air suspension engineering proof",
        "napa fuel",
        "new development tracker",
        "non-conformance",
        "oe data",
        "probe",
        "product comparison",
        "product engineering documentation",
        "quality assurance documentation",
        "quarantine",
        "repurpose units",
        "sensen shock development pictures",
        "suspension calculator",
        "templates",
        "test standards",
    ];

    public static bool IsIncludedFilePath(string[] segs) => segs.Length > 0 && IncludedFileFolders.Contains(FileNames.Key(segs[0]));

    /// <summary>Temp and lock files are never synced: Office owner files (~$), LibreOffice locks, Thumbs.db, desktop.ini and .tmp files.</summary>
    public static bool IsTempName(string name)
    {
        var n = name.ToLowerInvariant();
        return n.StartsWith("~$") || n.StartsWith(".~lock") || n is "thumbs.db" or "desktop.ini" or ".ds_store" || n.EndsWith(".tmp") || n.EndsWith(".crdownload") || n.EndsWith(".partial");
    }

    public static string PathKey(string[] segs) => string.Join('/', segs).ToLowerInvariant();


    // ---------- batch lookups for /check ----------

    /// <summary>
    /// What /check needs for one batch, loaded in a few queries instead of several per file. The web app and the database are in different
    /// places, so every query costs a network round trip: 200 files looked up one at a time took about 8 seconds.
    /// </summary>
    private sealed class CheckBatch
    {
        public Dictionary<(string Target, string Key), XDriveItem> Records { get; } = new();
        /// <summary>Every File Room folder: (parent, name key) -> folder.</summary>
        public Dictionary<(Guid?, string), Folder> Folders { get; } = new();
        public Dictionary<Guid, Folder> FoldersById { get; } = new();
        /// <summary>File Room files in the batch's folders: (folder, name key) -> file.</summary>
        public Dictionary<(Guid?, string), StoredFile> Files { get; } = new();
        public Dictionary<Guid, FileVersion> CurrentVersions { get; } = new();
        public HashSet<Guid> LockedFilledFileIds { get; } = new();
        public HashSet<(string Reference, string NameKey)> LockedFilledRefs { get; } = new();
        public Dictionary<Guid, List<DrawingWithRevs>> DrawingsByFolder { get; } = new();
    }

    private sealed record RevInfo(string FileName, long Size);
    private sealed record DrawingWithRevs(Drawing D, List<RevInfo> Revs);

    private CheckBatch? _batch;

    private async Task<CheckBatch> LoadBatchAsync(IReadOnlyCollection<SyncCheckItem> items, CancellationToken ct)
    {
        var b = new CheckBatch();
        var pathKeys = new HashSet<string>();
        var fileParents = new List<string[]>();
        var drawingParents = new List<string[]>();
        foreach (var item in items)
        {
            var segs = FileNames.SplitPath(item.Path);
            if (segs is null) continue;
            pathKeys.Add(PathKey(segs));
            if (item.Target == SyncTarget.Files) fileParents.Add(segs[..^1]);
            else if (item.Target == SyncTarget.Drawings) drawingParents.Add(segs[..^1]);
        }

        var keys = pathKeys.ToList();
        foreach (var r in await db.XDriveItems.AsNoTracking().Where(x => keys.Contains(x.PathKey)).ToListAsync(ct))
            b.Records.TryAdd((r.Target, r.PathKey), r);

        foreach (var f in await db.Folders.AsNoTracking().ToListAsync(ct))
        {
            b.Folders.TryAdd((f.ParentId, f.NameKey), f);
            b.FoldersById[f.Id] = f;
        }
        var folderIdsByKey = b.Folders.ToDictionary(kv => kv.Key, kv => kv.Value.Id);
        _folders = folderIdsByKey;

        if (fileParents.Count > 0)
        {
            var folderIds = new HashSet<Guid?>();
            foreach (var p in fileParents)
            {
                var (found, id) = WalkFolders(folderIdsByKey, p);
                if (found) folderIds.Add(id);
            }
            var ids = folderIds.Where(x => x is not null).Select(x => x!.Value).ToList();
            var wantRoot = folderIds.Contains(null);
            var filesIn = await db.Files.AsNoTracking()
                .Where(x => x.Scope == FileScope.Files && ((x.FolderId != null && ids.Contains(x.FolderId.Value)) || (wantRoot && x.FolderId == null)))
                .ToListAsync(ct);
            foreach (var f in filesIn) b.Files.TryAdd((f.FolderId, f.NameKey), f);

            var fileIds = filesIn.Select(f => f.Id).ToList();
            if (fileIds.Count > 0)
            {
                var current = filesIn.ToDictionary(f => f.Id, f => f.CurrentVersion);
                foreach (var v in await db.FileVersions.AsNoTracking().Where(v => fileIds.Contains(v.FileId)).ToListAsync(ct))
                    if (current.TryGetValue(v.FileId, out var n) && n == v.Number) b.CurrentVersions.TryAdd(v.FileId, v);
            }

            var locked = await (from ff in db.FilledForms.AsNoTracking()
                                where ff.LockedAt != null
                                join x in db.Files.AsNoTracking() on ff.FileId equals x.Id into xs
                                from x in xs.DefaultIfEmpty()
                                select new { ff.FileId, ff.SavedFileId, ff.Reference, NameKey = x != null ? x.NameKey : null }).ToListAsync(ct);
            foreach (var l in locked)
            {
                b.LockedFilledFileIds.Add(l.FileId);
                if (l.SavedFileId is { } sf) b.LockedFilledFileIds.Add(sf);
                if (l.Reference is not null && l.NameKey is not null) b.LockedFilledRefs.Add((l.Reference, l.NameKey));
            }
        }

        if (drawingParents.Count > 0)
        {
            var dmap = _drawingFolders ??= (await db.DrawingFolders.AsNoTracking().Select(f => new { f.ParentId, f.NameKey, f.Id }).ToListAsync(ct)).GroupBy(f => (f.ParentId, f.NameKey)).ToDictionary(g => g.Key, g => g.First().Id);
            var dfolderIds = new HashSet<Guid>();
            foreach (var p in drawingParents)
            {
                var (found, id) = WalkFolders(dmap, p);
                if (found && id is { } g) dfolderIds.Add(g);
            }
            if (dfolderIds.Count > 0)
            {
                var list = dfolderIds.ToList();
                var rows = await db.Drawings.AsNoTracking().Where(d => d.FolderId != null && list.Contains(d.FolderId.Value))
                    .Select(d => new { d, revs = d.Revisions.OrderByDescending(r => r.Seq).Select(r => new { r.FileName, r.Size }).ToList() })
                    .ToListAsync(ct);
                foreach (var g in rows.GroupBy(x => x.d.FolderId!.Value))
                    b.DrawingsByFolder[g.Key] = g.Select(x => new DrawingWithRevs(x.d, x.revs.Select(r => new RevInfo(r.FileName, r.Size)).ToList())).ToList();
            }
        }
        return b;
    }

    private static (bool found, Guid? id) WalkFolders(Dictionary<(Guid?, string), Guid> map, string[] segs)
    {
        Guid? current = null;
        foreach (var s in segs)
        {
            if (!map.TryGetValue((current, FileNames.Key(s)), out var id)) return (false, null);
            current = id;
        }
        return (true, current);
    }

    // ---------- deciding ----------

    public async Task<SyncDecision> DecideAsync(SyncCheckItem item, CancellationToken ct)
    {
        if (!SyncTarget.Known(item.Target)) return new("error", "Unknown target.");
        var segs = FileNames.SplitPath(item.Path);
        if (segs is null) return new("error", "That path isn't allowed.");
        if (segs.Any(IsTempName)) return new("skipped", "Temp or lock file.");
        foreach (var s in segs)
            if (FileNames.Problem(s) is { } p) return new("error", $"\"{s}\": {p}");
        // Refused here, not only on the laptop, so an older script or the scheduled watcher cannot upload them.
        if (XDriveLimits.SkipReason(item.Target, segs) is { } leftOut) return new("skipped", leftOut);
        // Part drawings go to the Drawings page, not the File Room. Any other top folder that isn't listed is named and left out.
        if (item.Target == SyncTarget.Files && FileNames.Key(segs[0]) == "part drawings")
            return new("skipped", "Part drawings are not copied into the File Room. Set DrawingsFolder to that folder so new drawings sync to the Drawings page. This file was left out.");
        if (item.Target == SyncTarget.Files && !IsIncludedFilePath(segs))
            return new("skipped", $"\"{segs[0]}\" isn't one of the X: folders the sync copies into the File Room. Check the spelling in config.txt. Nothing from it was added.");
        XDriveItem? rec;
        if (_batch is { } b) b.Records.TryGetValue((item.Target, PathKey(segs)), out rec);
        else rec = await db.XDriveItems.AsNoTracking().FirstOrDefaultAsync(x => x.Target == item.Target && x.PathKey == PathKey(segs), ct);
        return item.Target == SyncTarget.Files ? await DecideFileAsync(item, segs, rec, ct) : await DecideDrawingAsync(item, segs, rec, ct);
    }

    private static bool SameTime(DateTime? a, DateTime b) => a is { } x && Math.Abs((x - b).TotalSeconds) < 2;

    private async Task<SyncDecision> DecideFileAsync(SyncCheckItem item, string[] segs, XDriveItem? rec, CancellationToken ct)
    {
        var name = segs[^1];
        var key = FileNames.Key(name);
        var (found, folderId) = await FindFolderAsync(segs[..^1], drawings: false, ct);
        StoredFile? f;
        if (_batch is { } b) f = found ? b.Files.GetValueOrDefault((folderId, key)) : null;
        else f = found ? await db.Files.FirstOrDefaultAsync(x => x.FolderId == folderId && x.Scope == FileScope.Files && x.NameKey == key, ct) : null;
        if (f is null)
        {
            if (rec is { RecordId: not null } && rec.LastOutcome is "added" or "updated" or "unchanged")
                return new("review", "It was moved, renamed or deleted in the app after an earlier sync, so it isn't added back.");
            if (found && await FolderNameTakenAsync(folderId, key, ct))
                return new("error", "A folder with that name is already in that place in the app.");
            return new("new");
        }
        if (f.ArchivedAt is not null) return new("review", "This file is archived in the app, so the sync leaves it alone.") { File = f };
        if (rec is not null && rec.RecordId == f.Id && rec.LastSize == item.Size && SameTime(rec.LastModified, item.Modified))
            return new("unchanged") { File = f };

        var cur = _batch is { } bv ? bv.CurrentVersions.GetValueOrDefault(f.Id)
            : await db.FileVersions.AsNoTracking().FirstOrDefaultAsync(v => v.FileId == f.Id && v.Number == f.CurrentVersion, ct);
        if (cur is null) return new("error", "The app copy's current version wasn't found.") { File = f };
        var sha = item.Sha256?.Trim().ToLowerInvariant();
        if (sha is null && cur.Size == item.Size) return new("need-hash") { File = f };
        if (sha is not null && cur.Sha256 == sha) return new("unchanged") { File = f, AppSha = cur.Sha256 };
        if (sha is not null && rec is not null && rec.RecordId == f.Id && rec.LastSha == sha)
            return new("unchanged", "The X: copy hasn't changed since the last sync.") { File = f };

        // The X: copy differs from the app copy.
        if (await IsLockedFormFileAsync(f, ct)) return new("locked", "This is a locked Validation or Development form. It is never changed.") { File = f };
        var inPlace = await docs.SavesInPlaceAsync(f, ct);
        if (f.CheckedOutById is not null && !inPlace)
            return new("review", $"Checked out in the app by {f.CheckedOutByName}. It will sync after it's checked in.") { File = f };
        if (rec is not null && rec.RecordId == f.Id && rec.AppSha is not null)
            return cur.Sha256 != rec.AppSha
                ? new("conflict", "Changed in the app since the last sync and changed on the X: drive too, so neither copy was overwritten. Compare them and keep the right one.") { File = f }
                : new("update") { File = f, SavesInPlace = inPlace };
        // Never synced before: only an X: copy saved after the app copy replaces it.
        if (item.Modified > cur.UploadedAt) return new("update") { File = f, SavesInPlace = inPlace };
        return new("conflict", "The app copy is different and newer than the X: copy, so it wasn't overwritten.") { File = f };
    }

    private async Task<SyncDecision> DecideDrawingAsync(SyncCheckItem item, string[] segs, XDriveItem? rec, CancellationToken ct)
    {
        if (segs.Length > 2 && segs[0].Equals("Fuel Pump Drawings", StringComparison.OrdinalIgnoreCase) && FuelPumpLeftOut.Contains(segs[1].ToLowerInvariant()))
            return new("skipped", "Fuel Pump drawings: only the ALL folder is in the app.");
        if (segs.Length < 2) return new("skipped", "Drawings are synced from inside the drawing family folders only.");
        var name = segs[^1];
        var key = FileNames.Key(name);
        var (found, folderId) = await FindFolderAsync(segs[..^1], drawings: true, ct);
        List<DrawingWithRevs> inFolder = [];
        if (found)
        {
            if (_batch is { } b) inFolder = folderId is { } fid ? b.DrawingsByFolder.GetValueOrDefault(fid) ?? [] : [];
            else inFolder = (await db.Drawings.Where(d => d.FolderId == folderId)
                .Select(d => new { d, revs = d.Revisions.OrderByDescending(r => r.Seq).Select(r => new { r.FileName, r.Size }).ToList() })
                .ToListAsync(ct)).Select(x => new DrawingWithRevs(x.d, x.revs.Select(r => new RevInfo(r.FileName, r.Size)).ToList())).ToList();
        }
        // The extra copy is refused here, including on upload. The matching copy may already be in the app, in this
        // batch, or in an earlier batch of the same run. The file that is kept is not renamed.
        var seen = new List<string>();
        if (_batchPaths is not null) seen.AddRange(_batchPaths);
        var parent = string.Join('/', segs[..^1]);
        foreach (var drawing in inFolder)
            foreach (var rev in drawing.Revs)
                if (rev.FileName.Length > 0) seen.Add(parent.Length == 0 ? rev.FileName : parent + "/" + rev.FileName);
        if (XDriveLimits.IsExtraInvisibleCopy(segs, seen))
            return new("skipped", "This is a second copy of the same PDF. The names differ only by invisible characters after .pdf. One copy is kept and the file is not renamed.");
        if (found)
        {
            var latest = inFolder.FirstOrDefault(x => x.Revs.Count > 0 && FileNames.Key(x.Revs[0].FileName) == key);
            if (latest is not null)
            {
                if (latest.Revs[0].Size == item.Size) return new("unchanged") { Drawing = latest.D };
                if (rec is not null && rec.RecordId == latest.D.Id && rec.LastSize == item.Size) return new("unchanged", "The X: copy hasn't changed since the last sync.") { Drawing = latest.D };
                return new("review", $"Changed on the X: drive. Drawing revisions are only added by a person: open drawing {latest.D.DrawingNumber} and use Revise.") { Drawing = latest.D };
            }
            // an older revision's file still sitting on the X: drive
            var older = inFolder.FirstOrDefault(x => x.Revs.Any(r => FileNames.Key(r.FileName) == key));
            if (older is not null) return new("unchanged", "This is an earlier revision's file.") { Drawing = older.D };
            // Same drawing number (the file name without its extension) already in this folder, under a different file name. Don't add a second one.
            var stemKey = DrawingKeys.Key(Path.GetFileNameWithoutExtension(name));
            var byNumber = inFolder.FirstOrDefault(x => x.D.NumberKey == stemKey);
            if (byNumber is not null)
            {
                var size = byNumber.Revs.Count > 0 ? byNumber.Revs[0].Size : -1;
                if (size == item.Size) return new("unchanged", "This drawing is already in this folder. It was left as it is.") { Drawing = byNumber.D };
                return new("review", $"Changed on the X: drive. Drawing revisions are only added by a person: open drawing {byNumber.D.DrawingNumber} and use Revise.") { Drawing = byNumber.D };
            }
        }
        if (rec is { RecordId: not null } && rec.LastOutcome is "added" or "unchanged")
            return new("review", "It was moved or deleted in the app after an earlier sync, so it isn't added back.");
        return new("new");
    }

    /// <summary>
    /// A completed Validation or Development form is locked (see <see cref="RecordLock"/>): nobody can change it, so the sync never does either.
    /// Locked are: a file the lock marked, the file of a locked filled form or the File Room copy it was saved to, and the File Room original under
    /// 06_Test_Data_Projects that a locked filled form was copied from (same folder and file name).
    /// </summary>
    public async Task<bool> IsLockedFormFileAsync(StoredFile f, CancellationToken ct)
    {
        if (f.LockedAt is not null) return true;
        if (_batch is { } b)
        {
            if (b.LockedFilledFileIds.Contains(f.Id)) return true;
            var bref = ReferenceFromTrail(TrailInMemory(b, f.FolderId));
            return bref is not null && b.LockedFilledRefs.Contains((bref, f.NameKey));
        }
        if (await db.FilledForms.AnyAsync(x => (x.FileId == f.Id || x.SavedFileId == f.Id) && x.LockedAt != null, ct)) return true;
        var reference = await FilledReferenceAsync(f.FolderId);
        return reference is not null && await (from ff in db.FilledForms join x in db.Files on ff.FileId equals x.Id
                                              where ff.LockedAt != null && ff.Reference == reference && x.NameKey == f.NameKey select ff.Id).AnyAsync(ct);
    }

    /// <summary>The Filled Forms reference for a File Room folder under ISO Compliance documents / 06_Test_Data_Projects ("06_Test_Data_Projects / Validation Documents / ..."), as the filled forms import wrote it.</summary>
    private async Task<string?> FilledReferenceAsync(Guid? folderId)
    {
        if (folderId is null) return null;
        return ReferenceFromTrail(await files.BreadcrumbAsync(folderId));
    }

    private static string? ReferenceFromTrail(List<Folder> trail)
    {
        if (trail.Count < 2 || trail[0].ParentId is not null || trail[0].NameKey != "iso compliance documents" || trail[1].NameKey != "06_test_data_projects") return null;
        return string.Join(" / ", trail.Skip(1).Select(t => t.Name));
    }

    private static List<Folder> TrailInMemory(CheckBatch b, Guid? folderId)
    {
        var trail = new List<Folder>();
        var guard = 0;
        while (folderId is { } id && guard++ < 200)
        {
            if (!b.FoldersById.TryGetValue(id, out var f)) break;
            trail.Insert(0, f);
            folderId = f.ParentId;
        }
        return trail;
    }

    private async Task<bool> FolderNameTakenAsync(Guid? folderId, string key, CancellationToken ct)
    {
        if (_batch is { } b) return b.Folders.ContainsKey((folderId, key));
        return await db.Folders.AnyAsync(x => x.ParentId == folderId && x.NameKey == key, ct);
    }

    /// <summary>Which Filled Forms section a new File Room file belongs to, the same way the filled forms import decided it. None outside 06_Test_Data_Projects.</summary>
    private static (string Kind, string Label)? FilledSection(string[] segs)
    {
        if (segs.Length < 3 || FileNames.Key(segs[0]) != "iso compliance documents" || FileNames.Key(segs[1]) != "06_test_data_projects") return null;
        if (Forms.FilledImport.SkipExtensions.Contains(Path.GetExtension(FileNames.Key(segs[^1])))) return null;
        foreach (var s in segs[2..^1])
            if (Forms.FilledImport.Sections.TryGetValue(FileNames.Key(s), out var m)) return m;
        if (FileNames.Key(segs[^1]).StartsWith("lst-dev-001")) return (FormKind.Development, "Development");
        return null;
    }

    private async Task<(bool found, Guid? id)> FindFolderAsync(string[] segs, bool drawings, CancellationToken ct)
    {
        var map = drawings
            ? _drawingFolders ??= (await db.DrawingFolders.AsNoTracking().Select(f => new { f.ParentId, f.NameKey, f.Id }).ToListAsync(ct)).GroupBy(f => (f.ParentId, f.NameKey)).ToDictionary(g => g.Key, g => g.First().Id)
            : _folders ??= (await db.Folders.AsNoTracking().Select(f => new { f.ParentId, f.NameKey, f.Id }).ToListAsync(ct)).GroupBy(f => (f.ParentId, f.NameKey)).ToDictionary(g => g.Key, g => g.First().Id);
        Guid? current = null;
        foreach (var s in segs)
        {
            if (!map.TryGetValue((current, FileNames.Key(s)), out var id)) return (false, null);
            current = id;
        }
        return (true, current);
    }

    // ---------- applying ----------

    /// <summary>Checks a batch without changing anything when dryRun is set; otherwise records unchanged and flagged paths so the log and later runs know them.</summary>
    public async Task<List<object>> CheckAsync(SyncCheckRequest req, CancellationToken ct)
    {
        var results = new List<object>();
        var run = req.DryRun ? null : await RunAsync(req.RunId, req.Kind, req.Computer, ct);
        _batch = await LoadBatchAsync(req.Items ?? [], ct);
        XDriveSeenPaths.Add(req.RunId, (req.Items ?? []).Select(i => i.Path));
        _batchPaths = XDriveSeenPaths.Get(req.RunId);
        try
        {
            foreach (var item in req.Items ?? [])
            {
                SyncDecision d;
                try { d = await DecideAsync(item, ct); }
                catch (Exception e) { d = new("error", Short(e.Message)); }
                // A dry run doesn't make the laptop read the file to compare contents: say it would be checked instead of asking for the hash.
                var action = req.DryRun && d.Action == "need-hash" ? "would-check" : d.Action;
                var message = req.DryRun && d.Action == "need-hash" ? "Same size as the app copy. The dry run doesn't compare the contents; the real sync does." : d.Message;
                string[]? segs = FileNames.SplitPath(item.Path);
                // The File Room copy can already match while the Work instructions copy is missing or older. Ask for the file so that copy can be added or updated.
                if (d.Action == "unchanged" && segs is not null && IsWorkInstructionPath(segs))
                {
                    try
                    {
                        var wi = await DecideWorkInstructionAsync(item, segs, ct);
                        if (wi.Action is "send-new" or "send-update")
                        {
                            action = "update";
                            message = wi.Message;
                        }
                        else if (wi.Action is "review" or "conflict" or "error")
                        {
                            action = wi.Action;
                            message = wi.Message;
                            if (run is not null)
                                await RememberAsync(item with { Target = SyncTarget.WorkInstructions }, segs, wi.Action, wi.Message, wi.Id, wi.AppSha, null, synced: false, ct);
                        }
                        else if (wi.Action == "unchanged" && run is not null)
                            await RememberAsync(item with { Target = SyncTarget.WorkInstructions }, segs, "unchanged", wi.Message, wi.Id, wi.AppSha, null, synced: false, ct);
                    }
                    catch (Exception e) when (e is not OperationCanceledException)
                    {
                        action = "error";
                        message = Short(e.Message);
                    }
                }
                results.Add(new { target = item.Target, path = item.Path, action, message });
                if (run is null || action is "new" or "update" or "need-hash") continue;
                if (action != d.Action && d.Action == "unchanged" && segs is not null)
                {
                    // The file itself is unchanged. The note is about the Work instructions copy.
                    Count(run, action, item.Path, message);
                    if (!segs.Any(IsTempName))
                        await RememberAsync(item, segs, d.Action, d.Message, d.File?.Id, d.AppSha, appSize: null, synced: false, ct);
                    continue;
                }
                Count(run, d.Action, item.Path, d.Message);
                if (segs is not null && !segs.Any(IsTempName))
                    await RememberAsync(item, segs, d.Action, d.Message, d.File?.Id ?? d.Drawing?.Id, d.AppSha, appSize: null, synced: false, ct);
            }
        }
        finally { _batch = null; _batchPaths = null; }
        if (run is not null) { run.LastAt = DateTime.UtcNow; await db.SaveChangesAsync(ct); }
        return results;
    }

    public async Task<(string outcome, string? message, Guid? id)> UploadAsync(SyncCheckItem declared, IFormFile upload, Guid runId, string? kind, string? computer, CancellationToken ct)
    {
        string sha;
        await using (var s = upload.OpenReadStream()) sha = Convert.ToHexStringLower(await SHA256.HashDataAsync(s, ct));
        if (declared.Sha256 is { } given && !string.Equals(given.Trim(), sha, StringComparison.OrdinalIgnoreCase))
            return ("error", "The file changed while it was being sent. It will be sent again on the next pass.", null);
        if (upload.Length != declared.Size)
            return ("error", "The file changed while it was being sent. It will be sent again on the next pass.", null);
        var item = declared with { Sha256 = sha };
        var run = await RunAsync(runId, kind, computer, ct);
        var segs = FileNames.SplitPath(item.Path);
        XDriveSeenPaths.Add(runId, [item.Path]);
        _batchPaths = XDriveSeenPaths.Get(runId);
        SyncDecision d;
        try { d = await DecideAsync(item, ct); }
        catch (Exception e) { d = new("error", Short(e.Message)); }
        finally { _batchPaths = null; }

        (string outcome, string? message, Guid? id, string? appSha, long? appSize) r;
        try
        {
            r = d.Action switch
            {
                "new" when item.Target == SyncTarget.Files => await AddFileAsync(segs!, upload, ct),
                "new" => await AddDrawingAsync(segs!, upload, ct),
                "update" => await UpdateFileAsync(d, upload, ct),
                "need-hash" => ("unchanged", null, d.File?.Id, null, null),
                _ => (d.Action, d.Message, d.File?.Id ?? d.Drawing?.Id, null, null),
            };
        }
        catch (LockedRecordException)
        {
            // the app refused the save because the record is locked (the same refusal a person gets as a 409)
            db.ChangeTracker.Clear();
            run = await RunAsync(runId, kind, computer, ct);
            r = ("locked", "This record is locked in the app. It is never changed.", d.File?.Id, null, null);
        }
        if (item.Target == SyncTarget.Files && segs is not null && IsWorkInstructionPath(segs) && !segs.Any(IsTempName) && r.outcome is not "error")
        {
            try
            {
                var wi = await ApplyWorkInstructionAsync(item, segs, upload, ct);
                if (SyncDecision.Flagged(wi.Outcome) && !SyncDecision.Flagged(r.outcome))
                    run.Note($"{item.Path}: {wi.Message}");
                if (r.outcome is "unchanged" or "need-hash" && wi.Outcome is "added" or "updated")
                    r = (wi.Outcome, JoinNote(r.message, wi.Message), r.id ?? wi.Id, r.appSha ?? item.Sha256, r.appSize ?? item.Size);
                else
                    r = (r.outcome, JoinNote(r.message, wi.Message), r.id ?? wi.Id, r.appSha, r.appSize);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                db.ChangeTracker.Clear();
                run = await RunAsync(runId, kind, computer, ct);
                run.Note($"{item.Path}: Work instructions copy failed: {Short(e.Message)}");
            }
        }
        run = await RunAsync(runId, kind, computer, ct);
        Count(run, r.outcome, item.Path, r.message);
        if (segs is not null && !segs.Any(IsTempName))
            await RememberAsync(item, segs, r.outcome, r.message, r.id, r.appSha, r.appSize, synced: r.outcome is "added" or "updated", ct);
        run.LastAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return (r.outcome, r.message, r.id);
    }

    private async Task<(string, string?, Guid?, string?, long?)> AddFileAsync(string[] segs, IFormFile upload, CancellationToken ct)
    {
        var (folderId, err) = await files.EnsureFolderPathAsync(null, segs[..^1], SyncActor);
        if (err is not null) return ("error", err, null, null, null);
        await using var s = upload.OpenReadStream();
        var res = await files.AddAsync(folderId, segs[^1], s, AddMode.New, SyncActor, XDriveKeys.ActorName, ct);
        if (res.Outcome != "created" || res.File is null) return (res.Outcome == "conflict" ? "review" : "error", res.Message, res.File?.Id, null, null);
        string? note;
        try { note = await AddFilledCopyAsync(segs, res.File, upload, ct); }
        catch (Exception e) when (e is not OperationCanceledException) { db.ChangeTracker.Clear(); note = $"Added to the File Room, but the Filled Forms copy failed: {Short(e.Message)}"; }
        return ("added", note, res.File.Id, await CurrentShaAsync(res.File, ct), res.File.Size);
    }

    /// <summary>
    /// A new file under 06_Test_Data_Projects also goes into Filled Forms, like the filled forms import did: same file name, the folder as its reference.
    /// A Validation or Development copy is completed and locked in the same save that creates it.
    /// </summary>
    private async Task<string?> AddFilledCopyAsync(string[] segs, StoredFile roomFile, IFormFile upload, CancellationToken ct)
    {
        if (FilledSection(segs) is not { } section) return null;
        var reference = await FilledReferenceAsync(roomFile.FolderId);
        if (reference is null) return null;
        var already = await (from ff in db.FilledForms join x in db.Files on ff.FileId equals x.Id join t in db.FormTemplates on ff.TemplateId equals t.Id
                             where t.Kind == section.Kind && ff.Reference == reference && x.NameKey == roomFile.NameKey select ff.Id).AnyAsync(ct);
        if (already) return null;
        var templateId = await Forms.FilledImport.PlaceholderAsync(services, section.Kind, section.Label, SyncActor);
        var filled = new FilledForm { TemplateId = templateId, Reference = reference, TemplateVersion = 1, CreatedByName = XDriveKeys.ActorName, UpdatedByName = XDriveKeys.ActorName };
        await using var s = upload.OpenReadStream();
        var r = await files.AddOwnedAsync(FileScope.Filled, filled.Id, null, roomFile.Name, s, SyncActor, $"Copied from the File Room: {reference}", ct);
        if (r.File is null) return $"Added to the File Room, but the Filled Forms copy failed: {r.Message}";
        filled.FileId = r.File.Id;
        db.FilledForms.Add(filled);
        if (RecordLock.AppliesTo(section.Kind)) await RecordLock.LockFilledAsync(db, filled, "System");
        await db.SaveChangesAsync(ct);
        return RecordLock.AppliesTo(section.Kind) ? $"Also added to Filled Forms ({section.Label}) and locked." : $"Also added to Filled Forms ({section.Label}).";
    }

    private async Task<(string, string?, Guid?, string?, long?)> UpdateFileAsync(SyncDecision d, IFormFile upload, CancellationToken ct)
    {
        var f = d.File!;
        await using var s = upload.OpenReadStream();
        // Master files and Procedures save in place and keep their version number; other files get a new version, as an upload in the app does.
        var res = d.SavesInPlace
            ? await files.SaveInPlaceAsync(f, s, SyncActor, endOfSession: true, ct)
            : await files.AddVersionAsync(f, s, SyncActor, XDriveKeys.ActorName, ct);
        if (res.Outcome is not ("saved" or "versioned")) return (res.Outcome == "locked" ? "review" : "error", res.Message, f.Id, null, null);
        return ("updated", null, f.Id, await CurrentShaAsync(f, ct), f.Size);
    }

    private async Task<(string, string?, Guid?, string?, long?)> AddDrawingAsync(string[] segs, IFormFile upload, CancellationToken ct)
    {
        var name = segs[^1];
        var number = Path.GetFileNameWithoutExtension(name).Trim();
        if (number.Length == 0 || number.Length > 100) return ("error", "The drawing number (the file name without its extension) is empty or too long.", null, null, null);
        var (folderId, err) = await EnsureDrawingFolderPathAsync(segs[..^1], ct);
        if (err is not null) return ("error", err, null, null, null);
        var stemKey = DrawingKeys.Key(number);
        if (await db.Drawings.AnyAsync(d => d.FolderId == folderId && d.NumberKey == stemKey, ct))
            return ("review", "This drawing is already in this folder. It was left as it is.", null, null, null);
        var storageKey = StorageKeys.New();
        // A kept PDF may have invisible characters after .pdf. The stored name stays exactly as it is; the type is still PDF.
        var contentType = FileNames.ContentType(XDriveLimits.StripTrailingInvisible(name));
        await using (var s = upload.OpenReadStream()) await store.PutAsync(storageKey, s, contentType, ct);
        // Same as the drawings import: one drawing per file, the number is the file name without its extension, the revision is left blank for a person to type.
        var d = new Drawing { DrawingNumber = number, NumberKey = DrawingKeys.Key(number), FolderId = folderId, CreatedByName = XDriveKeys.ActorName, UpdatedByName = XDriveKeys.ActorName };
        d.Revisions.Add(new DrawingRevision
        {
            Seq = 1, Revision = "", Status = RevisionStatus.Released, FileName = name, StorageKey = storageKey, ContentType = contentType, Size = upload.Length,
            CreatedByName = XDriveKeys.ActorName, StatusChangedAt = DateTime.UtcNow, StatusChangedByName = XDriveKeys.ActorName,
        });
        db.Drawings.Add(d);
        await db.SaveChangesAsync(ct);
        await audit.RecordAsync("create", "drawing", d.Id.ToString(), $"Added drawing {number} ({name}) from the X: drive");
        return ("added", null, d.Id, null, upload.Length);
    }

    private async Task<(Guid? id, string? error)> EnsureDrawingFolderPathAsync(string[] segs, CancellationToken ct)
    {
        Guid? current = null;
        foreach (var seg in segs)
        {
            var key = FileNames.Key(seg);
            var existing = await db.DrawingFolders.Where(f => f.ParentId == current && f.NameKey == key).Select(f => (Guid?)f.Id).FirstOrDefaultAsync(ct);
            if (existing is { } id) { current = id; continue; }
            var folder = new DrawingFolder { ParentId = current, Name = seg, NameKey = key, CreatedByName = XDriveKeys.ActorName };
            db.DrawingFolders.Add(folder);
            await db.SaveChangesAsync(ct);
            await audit.RecordAsync("create", "drawing-folder", folder.Id.ToString(), $"Created drawing folder {seg} from the X: drive");
            current = folder.Id;
        }
        _drawingFolders = null;
        return (current, null);
    }

    /// <summary>
    /// Reports folders the laptop asks about. A folder already in the app is left as it is: it is not renamed, moved or deleted.
    /// A new folder is not created here. It is created when a file the sync is allowed to copy is added in it or under it,
    /// so an older laptop script cannot create a folder whose files are all left out.
    /// </summary>
    public async Task<List<object>> SyncFoldersAsync(SyncFoldersRequest req, CancellationToken ct)
    {
        var results = new List<object>();
        var run = req.DryRun ? null : await RunAsync(req.RunId, req.Kind, req.Computer, ct);
        var fileMap = (await db.Folders.AsNoTracking().Select(f => new { f.ParentId, f.NameKey, f.Id }).ToListAsync(ct))
            .GroupBy(f => (f.ParentId, f.NameKey)).ToDictionary(g => g.Key, g => g.First().Id);
        var drawMap = (await db.DrawingFolders.AsNoTracking().Select(f => new { f.ParentId, f.NameKey, f.Id }).ToListAsync(ct))
            .GroupBy(f => (f.ParentId, f.NameKey)).ToDictionary(g => g.Key, g => g.First().Id);
        var wiMap = (await db.WorkInstructionFolders.AsNoTracking().Select(f => new { f.ParentId, f.NameKey, f.Id }).ToListAsync(ct))
            .GroupBy(f => (f.ParentId, f.NameKey)).ToDictionary(g => g.Key, g => g.First().Id);
        foreach (var folder in req.Folders ?? [])
        {
            string action;
            string? message;
            try { (action, message) = await OneFolderAsync(folder, req.DryRun, fileMap, drawMap, wiMap, ct); }
            catch (Exception e) when (e is not OperationCanceledException) { action = "error"; message = Short(e.Message); }
            results.Add(new { target = folder.Target, path = folder.Path, action, message });
            if (run is null) continue;
            if (action == "added") Count(run, "added", folder.Path, message);
            else if (action == "unchanged") Count(run, "unchanged", folder.Path, null);
            else
            {
                Count(run, action, folder.Path, message);
                if (action == "skipped" && message is not null) run.Note($"{folder.Path}: {message}");
            }
        }
        if (run is not null) { run.LastAt = DateTime.UtcNow; _folders = null; _drawingFolders = null; await db.SaveChangesAsync(ct); }
        return results;
    }

    private async Task<(string Action, string? Message)> OneFolderAsync(SyncFolderItem folder, bool dryRun,
        Dictionary<(Guid?, string), Guid> fileMap, Dictionary<(Guid?, string), Guid> drawMap, Dictionary<(Guid?, string), Guid> wiMap, CancellationToken ct)
    {
        if (!SyncTarget.Known(folder.Target)) return ("error", "Unknown target.");
        var segs = FileNames.SplitPath(folder.Path);
        if (segs is null || segs.Length == 0) return ("error", "That path isn't allowed.");
        if (segs.Any(IsTempName)) return ("skipped", "Temp or lock file.");
        foreach (var s in segs)
            if (FileNames.Problem(s) is { } problem) return ("error", $"\"{s}\": {problem}");
        if (XDriveLimits.SkipFolderReason(segs) is { } leftOut) return ("skipped", leftOut);
        var drawings = folder.Target == SyncTarget.Drawings;
        if (!drawings && FileNames.Key(segs[0]) == "part drawings")
            return ("skipped", "Part drawings are not copied into the File Room. Set DrawingsFolder to that folder so new drawings sync to the Drawings page. This folder was left out.");
        if (!drawings && !IsIncludedFilePath(segs))
            return ("skipped", $"\"{segs[0]}\" isn't one of the X: folders the sync copies into the File Room. Check the spelling in config.txt. Nothing from it was added.");
        if (drawings && segs.Length >= 2 && segs[0].Equals("Fuel Pump Drawings", StringComparison.OrdinalIgnoreCase) && FuelPumpLeftOut.Contains(segs[1].ToLowerInvariant()))
            return ("skipped", "Fuel Pump drawings: only the ALL folder is in the app.");
        var map = drawings ? drawMap : fileMap;
        var exists = WalkFolders(map, segs).found;
        var wiSegs = IsWorkInstructionFolderPath(segs) ? segs[2..] : null;
        var wiMissing = exists && wiSegs is not null && !WalkFolders(wiMap, wiSegs).found;
        if (!exists)
        {
            // Not created from a folder list. The file upload creates it, and only when that file is one the sync copies.
            if (dryRun) return ("new", "This folder will be created when a file the sync copies is added in it or under it. A folder already in the app is left as it is.");
            return ("skipped", "This folder is not created on its own. It is created when a file the sync copies is added in it or under it. A folder already in the app is left as it is.");
        }
        if (!wiMissing) return ("unchanged", null);
        if (dryRun) return ("new", "This folder will be created when a file the sync copies is added in it or under it. A folder already in the app is left as it is.");
        if (wiMissing)
        {
            var (_, err) = await EnsureWorkInstructionFoldersAsync(wiSegs!, ct);
            if (err is not null) return ("error", err);
            RememberCreated(wiMap, wiSegs!, await WiIdsAlongAsync(wiSegs!, ct));
        }
        return ("added", "Created the folder. Existing folders were not renamed or moved.");
    }

    private static void RememberCreated(Dictionary<(Guid?, string), Guid> map, string[] segs, IReadOnlyList<Guid> ids)
    {
        Guid? parent = null;
        for (var i = 0; i < segs.Length && i < ids.Count; i++)
        {
            map[(parent, FileNames.Key(segs[i]))] = ids[i];
            parent = ids[i];
        }
    }

    private async Task<List<Guid>> IdsAlongAsync(string[] segs, bool drawings, CancellationToken ct)
    {
        var ids = new List<Guid>();
        Guid? current = null;
        foreach (var seg in segs)
        {
            var key = FileNames.Key(seg);
            var id = drawings
                ? await db.DrawingFolders.Where(f => f.ParentId == current && f.NameKey == key).Select(f => f.Id).FirstAsync(ct)
                : await db.Folders.Where(f => f.ParentId == current && f.NameKey == key).Select(f => f.Id).FirstAsync(ct);
            ids.Add(id);
            current = id;
        }
        return ids;
    }

    private async Task<List<Guid>> WiIdsAlongAsync(string[] segs, CancellationToken ct)
    {
        var ids = new List<Guid>();
        Guid? current = null;
        foreach (var seg in segs)
        {
            var key = FileNames.Key(seg);
            var id = await db.WorkInstructionFolders.Where(f => f.ParentId == current && f.NameKey == key).Select(f => f.Id).FirstAsync(ct);
            ids.Add(id);
            current = id;
        }
        return ids;
    }

    private async Task<string?> CurrentShaAsync(StoredFile f, CancellationToken ct) =>
        await db.FileVersions.AsNoTracking().Where(v => v.FileId == f.Id && v.Number == f.CurrentVersion).Select(v => v.Sha256).FirstOrDefaultAsync(ct);

    // ---------- bookkeeping ----------

    public async Task<XDriveRun> RunAsync(Guid id, string? kind, string? computer, CancellationToken ct)
    {
        var run = await db.XDriveRuns.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (run is not null) return run;
        run = new XDriveRun { Id = id, Kind = kind is "watch" ? "watch" : "scan", Computer = computer is { Length: > 0 } c ? c[..Math.Min(c.Length, 100)] : null };
        db.XDriveRuns.Add(run);
        await db.SaveChangesAsync(ct);
        return run;
    }

    private static void Count(XDriveRun run, string outcome, string path, string? message)
    {
        switch (outcome)
        {
            case "added": run.Added++; break;
            case "updated": run.Updated++; break;
            case "unchanged": run.Unchanged++; break;
            case "error": run.Errors++; run.Note($"{path}: {message}"); break;
            default:
                run.Skipped++;
                if (SyncDecision.Flagged(outcome)) run.Note($"{path}: {message}");
                break;
        }
    }

    private async Task RememberAsync(SyncCheckItem item, string[] segs, string outcome, string? message, Guid? recordId, string? appSha, long? appSize, bool synced, CancellationToken ct)
    {
        var key = PathKey(segs);
        var row = await db.XDriveItems.FirstOrDefaultAsync(x => x.Target == item.Target && x.PathKey == key, ct);
        if (row is null) { row = new XDriveItem { Target = item.Target, PathKey = key }; db.XDriveItems.Add(row); }
        row.Path = string.Join('/', segs);
        row.LastOutcome = outcome;
        row.LastMessage = message is null ? null : Short(message);
        row.LastSeenAt = DateTime.UtcNow;
        if (recordId is not null) row.RecordId = recordId;
        // The baseline (what both copies looked like) moves only when they match: after a sync, or when they're found the same.
        if (synced || outcome == "unchanged")
        {
            row.LastSha = item.Sha256 ?? row.LastSha;
            row.LastSize = item.Size;
            row.LastModified = item.Modified;
            row.SyncedAt = DateTime.UtcNow;
            if (appSha is not null) row.AppSha = appSha;
            row.AppSize = appSize ?? row.AppSize;
        }
        await db.SaveChangesAsync(ct);
    }

    private static string Short(string s) => s.Length > 600 ? s[..600] : s;
}
