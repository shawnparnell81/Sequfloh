namespace Torqd.Api.Domain;

public static class ProjectStatus
{
    public const string Open = "Open";
    public const string Closed = "Closed";
    public const string Cancelled = "Cancelled";
}

/// <summary>A project. Every work order made under it (or added to it) rolls up here with its time.</summary>
public class Project
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>Exactly as typed.</summary>
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    /// <summary>The person's own reference for the project, if they use one. Never generated.</summary>
    public string? Reference { get; set; }
    public string? Customer { get; set; }
    public string? Description { get; set; }
    public string? Notes { get; set; }
    public string Status { get; set; } = ProjectStatus.Open;
    public DateTime? ClosedAt { get; set; }
    public string? ClosedByName { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? CancelledByName { get; set; }
    public string? CancelReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid? CreatedById { get; set; }
    public string? CreatedByName { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
}

/// <summary>A cost line someone typed on a project. Not pulled from inventory.</summary>
public class ProjectCost
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public int Seq { get; set; }
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public string? Note { get; set; }
}

/// <summary>
/// Crew and day-worker time: one session of people who don't sign in (a crew of N) working on an order or a project.
/// Labor hours = (stop - start - paused) x crew size. Paused time is never counted.
/// </summary>
public class CrewSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? WorkOrderId { get; set; }
    public Guid? ProjectId { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime EndedAt { get; set; }
    public int PausedMinutes { get; set; }
    public int CrewSize { get; set; } = 1;
    /// <summary>Who led the crew or what crew it was, as typed.</summary>
    public string? Lead { get; set; }
    public string? Note { get; set; }
    public Guid? CreatedById { get; set; }
    public string? CreatedByName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public static class ChargebackScope
{
    public const string WorkOrder = "wo";
    public const string WorkOrders = "wos";
    public const string Project = "project";
    public const string Period = "period";
    public static readonly string[] All = [WorkOrder, WorkOrders, Project, Period];
}

public static class ChargebackStatus
{
    public const string Active = "Active";
    public const string Cancelled = "Cancelled";
}

/// <summary>A chargeback report, built with Sequfloh's rules (docs/chargeback-rules.md).</summary>
public class ChargebackReport
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>Handed out in order; shown as "Chargeback 12".</summary>
    public int Seq { get; set; }
    public string Title { get; set; } = "";
    public string Scope { get; set; } = ChargebackScope.WorkOrder;
    public Guid? ProjectId { get; set; }
    /// <summary>Project reports: also count time logged on the project itself (not on any order).</summary>
    public bool IncludeProjectTime { get; set; } = true;
    public DateTime? PeriodStart { get; set; }
    public DateTime? PeriodEnd { get; set; }
    public string? PeriodLabel { get; set; }
    public Guid? FilterTypeId { get; set; }
    public Guid? FilterLineId { get; set; }

    public string? Supplier { get; set; }
    public string? SupplierReference { get; set; }
    /// <summary>The order number as typed, for orders that aren't in the app.</summary>
    public string? WorkOrderNumber { get; set; }
    public string? PartNumber { get; set; }
    public string? PartDescription { get; set; }
    public string? TaskDescription { get; set; }
    public string? Result { get; set; }
    public int? QuantityInspected { get; set; }
    public int? QuantityBad { get; set; }
    public decimal? HourlyRate { get; set; }
    public string? DiscoveryMethod { get; set; }
    public string? SupplierPartNumber { get; set; }
    public string? LotCodes { get; set; }
    public string? RootCause { get; set; }
    public string? CorrectiveAction { get; set; }
    public string? Notes { get; set; }
    /// <summary>Sections ticked for the screen, print/PDF and Excel, comma separated.</summary>
    public string Sections { get; set; } = "";

    // Re-totalled from the linked orders every time the report is saved.
    public decimal CrewHours { get; set; }
    public decimal PeopleHours { get; set; }
    public decimal TotalHours { get; set; }
    public int Personnel { get; set; }
    public DateTime? DateFrom { get; set; }
    public DateTime? DateTo { get; set; }
    public decimal? LaborCost { get; set; }
    public decimal PartsCost { get; set; }
    public decimal OtherCost { get; set; }
    public decimal? Total { get; set; }
    public string TimeFingerprint { get; set; } = "";
    public DateTime? TotalledAt { get; set; }

    public string Status { get; set; } = ChargebackStatus.Active;
    public DateTime? CancelledAt { get; set; }
    public string? CancelledByName { get; set; }
    public string? CancelReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid? CreatedById { get; set; }
    public string? CreatedByName { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
}

/// <summary>A work order linked into a chargeback. Each can be left out without unlinking it.</summary>
public class ChargebackLink
{
    public Guid ReportId { get; set; }
    public Guid WorkOrderId { get; set; }
    public bool Excluded { get; set; }
    public int Seq { get; set; }
}

/// <summary>A part replaced, typed on the report (never pulled from stock).</summary>
public class ChargebackPart
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ReportId { get; set; }
    public int Seq { get; set; }
    public string PartNumber { get; set; } = "";
    public string? Description { get; set; }
    public decimal Quantity { get; set; } = 1;
    public decimal? UnitCost { get; set; }
}

/// <summary>Any other cost line on the report.</summary>
public class ChargebackCost
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ReportId { get; set; }
    public int Seq { get; set; }
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
}
