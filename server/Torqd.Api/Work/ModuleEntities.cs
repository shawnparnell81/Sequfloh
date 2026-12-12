namespace Torqd.Api.Work;

/// <summary>A site Shawn names himself. The list starts empty. A site does not limit what anyone can open.</summary>
public class Site
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    /// <summary>Plain tick. It does not change access or which records a person sees.</summary>
    public bool IsMain { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Optional repair profile for one part. It does not change the part, its drawing links, or existing repair orders.</summary>
public class RepairProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PartId { get; set; }
    public Guid? WorkInstructionId { get; set; }
    /// <summary>A drawing already linked to the part. Null when none is picked. The link on the part is not created or removed here.</summary>
    public Guid? DrawingId { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
}

/// <summary>Usual replacement parts on a repair profile. Not inventory and not a required test.</summary>
public class RepairProfilePart
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProfileId { get; set; }
    public int Seq { get; set; }
    public string PartNumber { get; set; } = "";
    public string? Description { get; set; }
    public decimal Quantity { get; set; }
    public string? Notes { get; set; }
}

/// <summary>A non-conformance record. The number is NCR-year-xxxx and stays editable.</summary>
public class NcrRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public string NumberKey { get; set; } = "";
    public Guid? PartId { get; set; }
    public string? PartNumber { get; set; }
    public string? PartDescription { get; set; }
    public Guid? DrawingId { get; set; }
    public int? QuantityAffected { get; set; }
    public string? Found { get; set; }
    public string? FoundByName { get; set; }
    /// <summary>The day the problem was found. Blank until a source or a person supplies it.</summary>
    public DateOnly? FoundOn { get; set; }
    /// <summary>The work order being worked when the problem was found. Not the repair order made from this NCR.</summary>
    public Guid? SourceWorkOrderId { get; set; }
    /// <summary>Where this NCR was raised from: inspection, fai, work-order, complaint, scar, or supplier. Blank when it was typed in.</summary>
    public string? SourceType { get; set; }
    public Guid? SourceId { get; set; }
    /// <summary>Yes, No, Not sure, or blank until someone with the decision permission answers.</summary>
    public string? Repairable { get; set; }
    /// <summary>From the Admin decision list when the answer is No. Yes is recorded as Repair.</summary>
    public string? Disposition { get; set; }
    public string? DispositionReason { get; set; }
    public Guid? DecidedById { get; set; }
    public string? DecidedByName { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? WorkOrderId { get; set; }
    public string? WorkOrderNumber { get; set; }
    public Guid? InspectionRequestId { get; set; }
    public string Status { get; set; } = "Open";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid CreatedById { get; set; }
    public string CreatedByName { get; set; } = "";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
}

/// <summary>One line on an inspection report: what was checked, the spec, what was found, and the result. Blank stays blank.</summary>
public class InspectionReportLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InspectionRequestId { get; set; }
    public int Seq { get; set; }
    public string? Parameter { get; set; }
    public string? Specification { get; set; }
    public string? Actual { get; set; }
    public string? Result { get; set; }
}

/// <summary>One development packet per part number. The part stays here until someone releases it.</summary>
public class DevelopmentPacket
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string PartNumber { get; set; } = "";
    public string PartKey { get; set; } = "";
    public string? Description { get; set; }
    public Guid? ProductLineId { get; set; }
    /// <summary>Open, Released to production, or Released to sell.</summary>
    public string Status { get; set; } = "Open";
    /// <summary>production or sell, blank until release. The two choices are recorded and otherwise do the same thing.</summary>
    public string? ReleaseChoice { get; set; }
    public DateTime? ReleasedAt { get; set; }
    public Guid? ReleasedById { get; set; }
    public string? ReleasedByName { get; set; }
    /// <summary>The Part Master part this released to, when one was added or already existed. Null when the part was not added.</summary>
    public Guid? ReleasedPartId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid CreatedById { get; set; }
    public string CreatedByName { get; set; } = "";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
}

/// <summary>A dated note. It is not edited after it is written.</summary>
public class DevelopmentNote
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PacketId { get; set; }
    public string Text { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid AuthorId { get; set; }
    public string AuthorName { get; set; } = "";
}

/// <summary>A drawing file kept inside the packet. It is not a Drawings-library drawing until release adds it.</summary>
public class DevelopmentDrawing
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PacketId { get; set; }
    public Guid FileId { get; set; }
    /// <summary>Typed by the person. Blank stays blank, and a blank number is not sent to Drawings.</summary>
    public string? DrawingNumber { get; set; }
    public string? Title { get; set; }
    /// <summary>Typed by the person. Never changed by a save or a release.</summary>
    public string? Revision { get; set; }
}

/// <summary>A development form, work order, or test-report file held on the packet. The original record is not renamed.</summary>
public class DevelopmentLink
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PacketId { get; set; }
    /// <summary>form, work-order, or test.</summary>
    public string Kind { get; set; } = "";
    public Guid TargetId { get; set; }
    /// <summary>The TRP name the person typed for a form, or blank.</summary>
    public string? Label { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByName { get; set; }
}
