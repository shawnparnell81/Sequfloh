namespace Torqd.Api.Domain;

public static class ReportKind
{
    public const string Monthly = "monthly";
    public const string Time = "time";
    public const string WorkOrders = "wo";
    public static readonly string[] All = [Monthly, Time, WorkOrders];
    public static string Label(string kind) => kind switch { Monthly => "Monthly report", Time => "Time report", _ => "Work order report" };
}

/// <summary>
/// A saved monthly, time or work order report: its period, filters, ticked sections and notes. The figures are worked out from the
/// app's own records each time it's opened, printed or exported, so they always match the work orders and timesheets.
/// </summary>
public class SavedReport
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Kind { get; set; } = ReportKind.Monthly;
    /// <summary>Numbered per kind: Monthly report 1, Time report 1, ...</summary>
    public int Seq { get; set; }
    public string Title { get; set; } = "";
    public DateTime PeriodStart { get; set; }
    /// <summary>Exclusive end.</summary>
    public DateTime PeriodEnd { get; set; }
    public string PeriodLabel { get; set; } = "";
    /// <summary>Time zone the days are counted in (the browser's zone when the report was made).</summary>
    public string TimeZone { get; set; } = "UTC";
    public Guid? FilterTypeId { get; set; }
    public Guid? FilterLineId { get; set; }
    public Guid? FilterProjectId { get; set; }
    public Guid? FilterUserId { get; set; }
    public string? FilterStatus { get; set; }
    public string? Notes { get; set; }
    public string Sections { get; set; } = "";
    public string Status { get; set; } = ChargebackStatus.Active;
    public string? CancelReason { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? CancelledByName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid? CreatedById { get; set; }
    public string? CreatedByName { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
}
