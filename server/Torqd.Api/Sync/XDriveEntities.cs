using Microsoft.EntityFrameworkCore;

namespace Torqd.Api.Sync;

/// <summary>Where a synced X: drive path goes: the File Room (folders and files) or the drawing folders.</summary>
public static class SyncTarget
{
    public const string Files = "files";
    public const string Drawings = "drawings";
    /// <summary>The work-instruction copy of a File Room path. The laptop never sends this; the server records it.</summary>
    public const string WorkInstructions = "wi";
    public static bool Known(string? t) => t is Files or Drawings;
}

/// <summary>
/// One X: drive path the sync has seen: which record it matches in the app, what the X: copy looked like at the last sync and what the
/// app copy looked like right after it. Comparing the app copy with <see cref="AppSha"/> is how an edit made in the app is spotted.
/// </summary>
public class XDriveItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Target { get; set; } = SyncTarget.Files;
    /// <summary>The path relative to the synced root, exactly as it is on the X: drive (forward slashes).</summary>
    public string Path { get; set; } = "";
    /// <summary>Lower-case copy of the path: one row per path.</summary>
    public string PathKey { get; set; } = "";
    /// <summary>The File Room file or the drawing this path matches.</summary>
    public Guid? RecordId { get; set; }
    public string? LastSha { get; set; }
    public long LastSize { get; set; }
    /// <summary>Last-modified time of the X: copy at the last sync (UTC).</summary>
    public DateTime? LastModified { get; set; }
    /// <summary>Content of the app copy right after the last sync (for drawings, the size is used instead).</summary>
    public string? AppSha { get; set; }
    public long AppSize { get; set; }
    public DateTime? SyncedAt { get; set; }
    /// <summary>added, updated, unchanged, conflict, locked, skipped or error.</summary>
    public string LastOutcome { get; set; } = "";
    public string? LastMessage { get; set; }
    public DateTime LastSeenAt { get; set; } = DateTime.UtcNow;
}

/// <summary>One pass of the sync program (a scan, or a batch the watcher picked up). Counts what happened; the sync log shows these.</summary>
public class XDriveRun
{
    public Guid Id { get; set; }
    public string Kind { get; set; } = "scan";
    public string? Computer { get; set; }
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastAt { get; set; } = DateTime.UtcNow;
    public DateTime? EndedAt { get; set; }
    public int Scanned { get; set; }
    public int Added { get; set; }
    public int Updated { get; set; }
    public int Unchanged { get; set; }
    public int Skipped { get; set; }
    public int Errors { get; set; }
    /// <summary>The first problems of this run, one per line ("path: reason").</summary>
    public string? Notes { get; set; }

    public void Note(string line)
    {
        var lines = (Notes ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (lines.Count >= 50) return;
        lines.Add(line.Length > 400 ? line[..400] : line);
        Notes = string.Join('\n', lines);
    }
}

public static class XDriveModel
{
    public static void Configure(ModelBuilder b)
    {
        b.Entity<XDriveItem>(e =>
        {
            e.ToTable("xdrive_items");
            e.HasKey(x => x.Id);
            e.Property(x => x.Target).HasMaxLength(20);
            e.Property(x => x.Path).HasMaxLength(2000);
            e.Property(x => x.PathKey).HasMaxLength(2000);
            e.Property(x => x.LastSha).HasMaxLength(64);
            e.Property(x => x.AppSha).HasMaxLength(64);
            e.Property(x => x.LastOutcome).HasMaxLength(20);
            e.Property(x => x.LastMessage).HasMaxLength(600);
            e.HasIndex(x => new { x.Target, x.PathKey }).IsUnique();
            e.HasIndex(x => x.LastOutcome);
        });
        b.Entity<XDriveRun>(e =>
        {
            e.ToTable("xdrive_runs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.Computer).HasMaxLength(100);
            e.HasIndex(x => x.StartedAt);
        });
    }
}
