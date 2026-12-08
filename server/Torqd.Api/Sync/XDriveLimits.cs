using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Torqd.Api.Files;

namespace Torqd.Api.Sync;

/// <summary>
/// What the X: drive sync leaves out. The laptop script skips these before it asks, and the server refuses them again,
/// so an older copy of the script (including the scheduled watcher) cannot upload them.
/// Nothing here renames or renumbers a file. A name is only read to decide whether to leave the file out.
/// </summary>
public static partial class XDriveLimits
{
    /// <summary>Invisible character some Fuel Pump PDFs carry after ".pdf". The two names are the same drawing.</summary>
    public const char InvisibleCopy = '\u200C';

    private static readonly HashSet<string> Pictures = ["jpg", "jpeg", "png", "bmp", "tif", "tiff", "gif", "webp"];
    private static readonly HashSet<string> Cad =
    [
        "dwg", "dxf", "dwl", "dwl2", "step", "stp", "iges", "igs", "stl", "obj", "ply",
        "ipt", "iam", "idw", "sldprt", "sldasm", "slddrw", "3dm", "sat", "prt", "asm", "catpart", "catproduct",
    ];
    private static readonly HashSet<string> Archives = ["zip", "rar", "7z", "tar", "gz", "tgz", "bz2", "xz", "cab", "iso"];
    private static readonly HashSet<string> Videos = ["mp4", "mov", "avi", "wmv", "mkv", "m4v", "mpeg", "mpg", "webm", "flv", "3gp"];
    // .bak, .bat, .cmd, and the same kind of backup copy (Word .wbk, Excel .xlk, and the usual backup suffixes).
    private static readonly HashSet<string> Backups = ["bak", "bat", "cmd", "wbk", "xlk", "orig", "backup", "bkp", "old"];
    // Program files for now. Probe xml, json and licence files are handled with the Probe folder, not every xml in the File Room.
    private static readonly HashSet<string> Programs = ["dll", "exe", "lib", "sys", "application", "manifest", "config", "ini", "cat", "inf"];

    [GeneratedRegex(@"(^|[\s_\-])old(\s+\d+)?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OldDrawingCopy();

    /// <summary>Why this file is left out, or null when the sync may still copy it.</summary>
    public static string? SkipReason(string target, string[] segs)
    {
        if (ExcludedFolder(segs) is { } folder)
            return $"The {folder} folder is left out of the sync.";
        var name = segs[^1];
        if (IsEquipmentList(name))
            return "LST-EQP-001 is kept as it is in the app. It is not updated from the X: drive.";
        var ext = Extension(name);
        if (Pictures.Contains(ext)) return "Pictures are left out of the sync.";
        if (Cad.Contains(ext)) return "CAD files are left out of the sync.";
        if (Archives.Contains(ext)) return "Packed archives are left out of the sync.";
        if (Videos.Contains(ext)) return "Videos are left out of the sync.";
        if (Backups.Contains(ext)) return "Backup and batch files are left out of the sync.";
        if (Programs.Contains(ext) || IsProbeProgramFile(segs, ext)) return "Program files are left out of the sync for now.";
        if (target == SyncTarget.Drawings)
        {
            if (ext != "pdf") return "Only PDF drawings are copied. This file was left out.";
            if (IsOldDrawingCopy(name)) return "OLD drawing copies are left out. The drawing already filed is left as it is.";
        }
        return null;
    }

    /// <summary>Why this folder is left out, or null when it may be created. An existing folder is never renamed.</summary>
    public static string? SkipFolderReason(string[] segs) =>
        ExcludedFolder(segs) is { } folder ? $"The {folder} folder is left out of the sync." : null;

    /// <summary>
    /// True when this drawing PDF is the extra copy of a pair whose names differ only by invisible U+200C characters after .pdf.
    /// The copy with fewer of those characters is the one kept. The file itself is not renamed.
    /// </summary>
    public static bool IsExtraInvisibleCopy(string[] segs, IReadOnlyCollection<string>? batchPaths)
    {
        if (batchPaths is null || batchPaths.Count == 0) return false;
        var name = segs[^1];
        var extra = TrailingInvisible(name);
        if (extra == 0) return false;
        var stripped = StripTrailingInvisible(name);
        foreach (var raw in batchPaths)
        {
            var other = FileNames.SplitPath(raw);
            if (other is null || other.Length != segs.Length) continue;
            var sameFolder = true;
            for (var i = 0; i < segs.Length - 1; i++)
                if (!other[i].Equals(segs[i], StringComparison.OrdinalIgnoreCase)) { sameFolder = false; break; }
            if (!sameFolder) continue;
            var otherName = other[^1];
            if (otherName.Equals(name, StringComparison.Ordinal)) continue;
            if (!StripTrailingInvisible(otherName).Equals(stripped, StringComparison.OrdinalIgnoreCase)) continue;
            if (TrailingInvisible(otherName) < extra) return true;
        }
        return false;
    }

    public static string StripTrailingInvisible(string name)
    {
        var end = name.Length;
        while (end > 0 && name[end - 1] == InvisibleCopy) end--;
        return end == name.Length ? name : name[..end];
    }

    /// <summary>Extension in lower case, ignoring invisible characters after the real extension. The file name is not changed.</summary>
    public static string Extension(string name)
    {
        var n = StripTrailingInvisible(name);
        var i = n.LastIndexOf('.');
        return i < 0 || i == n.Length - 1 ? "" : n[(i + 1)..].ToLowerInvariant();
    }

    public static bool IsEquipmentList(string name) =>
        StripTrailingInvisible(name).StartsWith("LST-EQP-001", StringComparison.OrdinalIgnoreCase);

    public static bool IsOldDrawingCopy(string name)
    {
        var stem = FileNames.Stem(StripTrailingInvisible(name));
        return OldDrawingCopy().IsMatch(stem);
    }

    private static int TrailingInvisible(string name)
    {
        var n = 0;
        for (var i = name.Length - 1; i >= 0 && name[i] == InvisibleCopy; i--) n++;
        return n;
    }

    /// <summary>The excluded folder's name as it should be said in a message, or null.</summary>
    public static string? ExcludedFolder(string[] segs)
    {
        foreach (var s in segs)
        {
            if (s.Equals("3D Scans", StringComparison.OrdinalIgnoreCase) || FileNames.Key(s) == "3d scans") return "3D Scans";
            if (FileNames.Key(s) == "ctw automation") return "CTW Automation";
            if (FileNames.Key(s) == "suspension calculator") return "Suspension Calculator";
        }
        return null;
    }

    private static bool IsProbeProgramFile(string[] segs, string ext)
    {
        if (segs.Length == 0 || !segs[0].Equals("Probe", StringComparison.OrdinalIgnoreCase)) return false;
        if (ext is "xml" or "json" or "lic" or "licence" or "license") return true;
        var leaf = StripTrailingInvisible(segs[^1]);
        return leaf.Equals("licence", StringComparison.OrdinalIgnoreCase)
            || leaf.Equals("license", StringComparison.OrdinalIgnoreCase)
            || leaf.StartsWith("licence.", StringComparison.OrdinalIgnoreCase)
            || leaf.StartsWith("license.", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// Drawing paths already seen in this sync run, including earlier check batches. An upload can then refuse the extra
/// copy of a Fuel Pump PDF even when the matching copy was not in the same batch. Kept in this process for a few hours.
/// </summary>
public static class XDriveSeenPaths
{
    private static readonly ConcurrentDictionary<Guid, SeenRun> Runs = new();

    private sealed class SeenRun
    {
        public DateTime At { get; } = DateTime.UtcNow;
        public ConcurrentDictionary<string, byte> Paths { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public static void Add(Guid runId, IEnumerable<string?> paths)
    {
        if (runId == Guid.Empty) return;
        var run = Runs.GetOrAdd(runId, _ => new SeenRun());
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path)) continue;
            run.Paths.TryAdd(path.Replace('\\', '/'), 0);
        }
        if (Runs.Count > 40) Prune();
    }

    public static HashSet<string> Get(Guid runId)
    {
        if (!Runs.TryGetValue(runId, out var run)) return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return new HashSet<string>(run.Paths.Keys, StringComparer.OrdinalIgnoreCase);
    }

    private static void Prune()
    {
        var cutoff = DateTime.UtcNow.AddHours(-6);
        foreach (var kv in Runs)
            if (kv.Value.At < cutoff) Runs.TryRemove(kv.Key, out _);
    }
}
