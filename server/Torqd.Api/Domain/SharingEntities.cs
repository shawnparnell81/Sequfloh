namespace Torqd.Api.Domain;

public static class ShareKind
{
    public const string File = "file";
    public const string Report = "report";
}

/// <summary>
/// A link that opens one file or one saved report without browsing the rest of TORQ'D. Only a hash of the link's token is kept,
/// so the link is shown once when it's made. Every link expires, and can be turned off early.
/// </summary>
public class ShareLink
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Kind { get; set; } = ShareKind.File;
    public Guid TargetId { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    /// <summary>When true, the person opening it must be signed in to TORQ'D.</summary>
    public bool SignedInOnly { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid? CreatedById { get; set; }
    public string? CreatedByName { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? RevokedByName { get; set; }
    public int Opens { get; set; }
    public DateTime? LastOpenedAt { get; set; }
}

/// <summary>An invitation to join TORQ'D. The person picks their own password from the link. Only a hash of the token is kept.</summary>
public class UserInvite
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string RoleIds { get; set; } = "";
    public string TokenHash { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByName { get; set; }
    public DateTime? EmailedAt { get; set; }
    public DateTime? AcceptedAt { get; set; }
    public Guid? UserId { get; set; }
    public DateTime? RevokedAt { get; set; }
}

public static class ScheduleFrequency
{
    public const string Daily = "daily";
    public const string Weekly = "weekly";
    public const string Monthly = "monthly";
    public static readonly string[] All = [Daily, Weekly, Monthly];
}

/// <summary>When a saved report runs by itself, and who gets it. One schedule per report.</summary>
public class ReportSchedule
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ReportId { get; set; }
    public string Frequency { get; set; } = ScheduleFrequency.Weekly;
    /// <summary>0 = Sunday ... 6 = Saturday, for weekly.</summary>
    public int DayOfWeek { get; set; } = 1;
    /// <summary>1-28, for monthly.</summary>
    public int DayOfMonth { get; set; } = 1;
    /// <summary>Hour of the day (0-23) in the report's time zone.</summary>
    public int Hour { get; set; } = 7;
    /// <summary>"previous": the day, week or month just finished. "report": the report's own saved period.</summary>
    public string Period { get; set; } = "previous";
    /// <summary>xlsx or csv.</summary>
    public string Format { get; set; } = "xlsx";
    /// <summary>TORQ'D user ids, comma separated.</summary>
    public string Recipients { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTime NextRunAt { get; set; }
    public DateTime? LastRunAt { get; set; }
    public string? LastResult { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByName { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
}

/// <summary>One finished run of a scheduled report: the file it made, kept so it can be downloaded from the report.</summary>
public class ReportRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ReportId { get; set; }
    public DateTime RanAt { get; set; } = DateTime.UtcNow;
    public string PeriodLabel { get; set; } = "";
    public string FileName { get; set; } = "";
    public string StorageKey { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long Size { get; set; }
    public int Emailed { get; set; }
    public string Result { get; set; } = "";
}
