namespace Torqd.Api.Domain;

/// <summary>What extra fields a work order type brings: none, a repair parts list and work instruction, or an FAI drawing and validation form.</summary>
public static class WoKind
{
    public const string Standard = "standard";
    public const string Repair = "repair";
    public const string Fai = "fai";
    public static readonly string[] All = [Standard, Repair, Fai];
}

/// <summary>A work order type. Admin names it, sets its prefix and number, and turns it on or off.</summary>
public class WorkOrderType
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    /// <summary>Goes in front of the order number, exactly as Admin typed it.</summary>
    public string Prefix { get; set; } = "";
    public string PrefixKey { get; set; } = "";
    public string Kind { get; set; } = WoKind.Standard;
    /// <summary>One of the board's type colors (orange, yellow, green, blue, red, violet, ink).</summary>
    public string Color { get; set; } = "orange";
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
    /// <summary>The next number this type hands out, so numbering can carry on from an older system.</summary>
    public int NextNumber { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public static class WoStatus
{
    public const string New = "New";
    public const string InWork = "In work";
    public const string OnHold = "On hold";
    public const string Closed = "Closed";
    public const string Cancelled = "Cancelled";
    /// <summary>FAI only: failed at close and waiting for an engineer to decide. Not open for work.</summary>
    public const string FaiReview = "FAI review";
    /// <summary>FAI only: an engineer did not accept the failed result. Stays visible with the reviewer's note.</summary>
    public const string FaiNotAccepted = "FAI not accepted";
    public static readonly string[] Open = [New, InWork, OnHold];
    public static readonly string[] All = [New, InWork, OnHold, FaiReview, FaiNotAccepted, Closed, Cancelled];
}

/// <summary>The result picked when an FAI work order is closed, and what became of it.</summary>
public static class FaiResults
{
    public const string Pass = "Pass";
    public const string Fail = "Fail";
    public const string PassWithConcession = "Pass with concession";
    public const string PendingReview = "Pending review";
    public const string NotAccepted = "Not accepted";
    /// <summary>The only concession reasons the person closing the order may use. Reviewers may pass any failure with a note.</summary>
    public static readonly string[] TechConcessionReasons = ["Paint thickness", "Hardware code"];
}

public class WorkOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public string NumberKey { get; set; } = "";
    public Guid TypeId { get; set; }
    public string Title { get; set; } = "";
    public string Status { get; set; } = WoStatus.New;
    public string? Customer { get; set; }
    public int? Quantity { get; set; }
    public string? Notes { get; set; }
    /// <summary>One of the Admin's priority list. Normal when not picked.</summary>
    public string Priority { get; set; } = "Normal";
    /// <summary>The day the order should be done by. Optional; blank means no due date.</summary>
    public DateOnly? DueDate { get; set; }
    /// <summary>What was found, in the tech's own words. Optional; feeds the chargeback Findings section.</summary>
    public string? Findings { get; set; }
    /// <summary>What work was done, in the tech's own words. Optional; blank until someone types it.</summary>
    public string? WorkCompleted { get; set; }
    /// <summary>The order carries an 8D report (attached in its files). Not offered on Validation or FAI orders.</summary>
    public bool Include8D { get; set; }
    // Structured findings, like Sequfloh's: all optional and blank until someone types them. The Findings text above stays as it is.
    public DateOnly? DateDiscovered { get; set; }
    public string? DiscoveredBy { get; set; }
    public string? PurchaseOrder { get; set; }
    public int? QtyAffected { get; set; }
    public string? WarrantyClaim { get; set; }
    public string? RecallNumber { get; set; }
    public string? RepairMethod { get; set; }
    /// <summary>How this order's tester result files are read (JSON: result column and pass values), remembered once set. Blank means the defaults.</summary>
    public string? TestColumns { get; set; }

    public Guid? PartId { get; set; }
    /// <summary>The part number as it was when the order was made, so the record stays true if the part changes later.</summary>
    public string? PartNumber { get; set; }
    public string? PartDescription { get; set; }
    public Guid? ProductLineId { get; set; }

    /// <summary>The first drawing linked to the order (by drawing number) and the revision current when it was linked. Kept in step with work_order_drawing_links.</summary>
    public Guid? DrawingId { get; set; }
    public Guid? DrawingRevisionId { get; set; }
    public string? DrawingNumber { get; set; }
    public string? DrawingRevision { get; set; }
    /// <summary>FAI: the blank validation form picked from the Forms library. The blank is never written to; filling makes a copy on this order.</summary>
    public Guid? ValidationFormId { get; set; }
    /// <summary>Repair: the work instruction picked from the list, or none.</summary>
    public Guid? WorkInstructionId { get; set; }
    /// <summary>The project this order was made under or added to, if any. Its time rolls up to the project.</summary>
    public Guid? ProjectId { get; set; }
    /// <summary>Optional site from the sites list. Blank until someone picks one. It does not limit who can see the order.</summary>
    public Guid? SiteId { get; set; }

    /// <summary>Off unless someone turned it on when making the order.</summary>
    public bool SignOffRequired { get; set; }
    public DateTime? SignedOffAt { get; set; }
    public Guid? SignedOffById { get; set; }
    public string? SignedOffByName { get; set; }
    public string? SignOffNote { get; set; }

    public string? HoldReason { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public Guid? ClosedById { get; set; }
    public string? ClosedByName { get; set; }
    public string? CloseNote { get; set; }

    /// <summary>FAI: "Pass" or "Fail", as picked at close. Anything on the filled form is for information only.</summary>
    public string? FaiResult { get; set; }
    /// <summary>FAI: Pass, Pass with concession, Pending review or Not accepted.</summary>
    public string? FaiDisposition { get; set; }
    public string? FaiConcessionReason { get; set; }
    public string? FaiResultNote { get; set; }
    public DateTime? FaiResultAt { get; set; }
    public string? FaiResultByName { get; set; }
    /// <summary>FAI: the engineering reviewer's decision on a failed order.</summary>
    public string? FaiDecisionNote { get; set; }
    public DateTime? FaiDecidedAt { get; set; }
    public Guid? FaiDecidedById { get; set; }
    public string? FaiDecidedByName { get; set; }

    public DateTime? CancelledAt { get; set; }
    public string? CancelledByName { get; set; }
    public string? CancelReason { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid? CreatedById { get; set; }
    public string? CreatedByName { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
}

/// <summary>A work order number that has been handed out and must not be reused, including after the order is deleted.</summary>
public class WorkOrderIssuedNumber
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public string NumberKey { get; set; } = "";
    public DateTime ReservedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Everyone who has worked an order: claimed it, joined it, was assigned, or clocked time on it.</summary>
public class WorkOrderCrew
{
    public Guid WorkOrderId { get; set; }
    public Guid UserId { get; set; }
    public string UserName { get; set; } = "";
    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
    /// <summary>"claimed", "joined" or "assigned".</summary>
    public string How { get; set; } = "joined";
}

/// <summary>A saved starting point for a new work order: type, description, part and the usual settings. Starting from one only fills the New order form.</summary>
public class WorkOrderTemplate
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    public Guid TypeId { get; set; }
    public string Title { get; set; } = "";
    public Guid? PartId { get; set; }
    public string? PartNumber { get; set; }
    public string? Customer { get; set; }
    public int? Quantity { get; set; }
    public string? Notes { get; set; }
    public string Priority { get; set; } = "Normal";
    public bool SignOffRequired { get; set; }
    public bool Include8D { get; set; }
    public Guid? WorkInstructionId { get; set; }
    public Guid? ValidationFormId { get; set; }
    /// <summary>Repair parts list lines as JSON, or null.</summary>
    public string? PartsJson { get; set; }
    public Guid? CreatedById { get; set; }
    public string? CreatedByName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A line on a repair order's parts list. Not tied to inventory; the ERP owns that.</summary>
public class WorkOrderPart
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkOrderId { get; set; }
    public int Seq { get; set; }
    public string PartNumber { get; set; } = "";
    public string? Description { get; set; }
    public decimal Quantity { get; set; } = 1;
    public string? Notes { get; set; }
}

/// <summary>Time on a work order, or general work when there is no order. A running clock has no end yet.</summary>
public class TimeEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string UserName { get; set; } = "";
    public Guid? WorkOrderId { get; set; }
    /// <summary>Time on a project itself rather than one of its orders.</summary>
    public Guid? ProjectId { get; set; }
    /// <summary>What the time was for when it isn't on an order, in the person's own words.</summary>
    public string? Activity { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public string? Note { get; set; }
    /// <summary>"clock", "manual" (added after the fact) or "pause" (Break or Lunch off a job; never job time).</summary>
    public string Source { get; set; } = "clock";
    /// <summary>On a pause: the job to go back to when the pause ends.</summary>
    public Guid? ResumeWorkOrderId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
}

public static class CorrectionStatus
{
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
}

/// <summary>A request to change the start or end of a time entry. Applied only when someone approves it.</summary>
public class TimeCorrection
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TimeEntryId { get; set; }
    public Guid UserId { get; set; }
    public string UserName { get; set; } = "";
    public DateTime StartedAt { get; set; }
    public DateTime EndedAt { get; set; }
    public string Reason { get; set; } = "";
    public string Status { get; set; } = CorrectionStatus.Pending;
    public DateTime? OldStartedAt { get; set; }
    public DateTime? OldEndedAt { get; set; }
    public string? DecidedByName { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}


/// <summary>A tester result file on a work order (CSV, XLSX, PDF or TXT). The file itself is one of the order's files; this keeps what was read from it.
/// CSV and XLSX files are read into tested, passed and failed counts; the others are kept without counts.</summary>
public class WorkOrderTestFile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkOrderId { get; set; }
    public Guid FileId { get; set; }
    public string FileName { get; set; } = "";
    public string? Batch { get; set; }
    public DateOnly? TestDate { get; set; }
    public int? Tested { get; set; }
    public int? Passed { get; set; }
    public int? Failed { get; set; }
    /// <summary>JSON list of { column, min, average, max, count } read from the value columns.</summary>
    public string KeyValues { get; set; } = "[]";
    public string? UploadedByName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A drawing someone linked to a work order. The drawing file, name and revision are never changed.</summary>
public class WorkOrderDrawingLink
{
    public Guid WorkOrderId { get; set; }
    public Guid DrawingId { get; set; }
    /// <summary>The revision current when the drawing was linked, so the order keeps that file if a newer revision is added later.</summary>
    public Guid? DrawingRevisionId { get; set; }
    public DateTime LinkedAt { get; set; } = DateTime.UtcNow;
    public string? LinkedByName { get; set; }
    /// <summary>"manual" (picked on the order) or "carried" (copied from an older work order that already had a drawing on it).</summary>
    public string Method { get; set; } = "manual";
}

/// <summary>Statuses on the FAI parts list. The first three are the On the Water report's own words.</summary>
public static class FaiPartStatus
{
    public const string ToBeShipped = "To Be Shipped";
    public const string InTransit = "In Transit";
    public const string Received = "Received";
    public const string AwaitingOrder = "Awaiting Order";
    public const string InWork = "In Work";
    public const string Completed = "Completed";
    public static readonly string[] All = [ToBeShipped, InTransit, Received, AwaitingOrder, InWork, Completed];
    public static readonly string[] FromReport = [Received, InTransit, ToBeShipped];
}

/// <summary>
/// One part waiting on or in first-article inspection. Completed rows stay in the database and are left off the list.
/// A part number is the text as it was written, with only surrounding spaces removed.
/// </summary>
public class FaiPart
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string PartNumber { get; set; } = "";
    /// <summary>The product line text from the report or from the person who added the row. Not a product line id.</summary>
    public string? ProductLine { get; set; }
    public DateOnly? EstimatedArrival { get; set; }
    /// <summary>Typed by a person. Import never changes it, and it stays blank until someone types it.</summary>
    public DateOnly? FaiDueDate { get; set; }
    public string Status { get; set; } = "";
    /// <summary>The FAI work order created for this part number, once there is one.</summary>
    public Guid? WorkOrderId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

