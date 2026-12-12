namespace Torqd.Api.Quality;

/// <summary>Corrective and preventive action, worked as an 8D. Numbers are CAPA-year-xxxx, suggested and still editable.</summary>
public class CapaRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public string NumberKey { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>Corrective or Preventive.</summary>
    public string Kind { get; set; } = "Corrective";
    /// <summary>Where it came from: NCR, Complaint, Audit, SCAR, Management review, SPC, Risk, Other.</summary>
    public string Source { get; set; } = "NCR";
    public string? Severity { get; set; }
    public Guid? PartId { get; set; }
    public string? PartNumber { get; set; }
    public Guid? NcrId { get; set; }
    public Guid? ComplaintId { get; set; }
    public Guid? SupplierId { get; set; }
    /// <summary>Optional customer this 8D is sent to. Blank until someone picks one from the customer list.</summary>
    public Guid? CustomerId { get; set; }
    // The 8 disciplines. All optional until the step that needs them.
    public string? Team { get; set; }                 // D1
    public string? Problem { get; set; }              // D2
    public string? Containment { get; set; }          // D3
    public string? RootCauseMethod { get; set; }      // D4 (5 Why, Ishikawa, Is / Is not, Fault tree, Other)
    public string? RootCause { get; set; }            // D4
    public string? EscapePoint { get; set; }          // D4: why it was not caught
    public string? Verification { get; set; }         // D6: effectiveness
    public string? Prevention { get; set; }           // D7: systemic / lessons learned
    public string? Closure { get; set; }              // D8: team recognition and closure note
    public string? OwnerName { get; set; }
    public Guid? OwnerId { get; set; }
    public DateOnly? DueDate { get; set; }
    /// <summary>Open, In progress, Verifying, Closed, Cancelled.</summary>
    public string Status { get; set; } = "Open";
    public DateTime? ClosedAt { get; set; }
    public string? ClosedByName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid CreatedById { get; set; }
    public string CreatedByName { get; set; } = "";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
}

/// <summary>One action on a CAPA (D3 containment, D5/D6 corrective, D7 preventive).</summary>
public class CapaAction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CapaId { get; set; }
    /// <summary>Containment, Corrective, Preventive.</summary>
    public string Kind { get; set; } = "Corrective";
    public string Description { get; set; } = "";
    public string? OwnerName { get; set; }
    public DateOnly? DueDate { get; set; }
    /// <summary>Open, Done, Verified.</summary>
    public string Status { get; set; } = "Open";
    public DateTime? DoneAt { get; set; }
    public string? VerifiedByName { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A customer complaint or warranty claim. Numbers are CC-year-xxxx.</summary>
public class ComplaintRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public string NumberKey { get; set; } = "";
    public string Title { get; set; } = "";
    public Guid? CustomerId { get; set; }
    public string? CustomerName { get; set; }
    public string? CustomerReference { get; set; }
    /// <summary>Warranty claim, Field failure, Fitment, Noise / vibration, Cosmetic, Performance, Packaging / labeling, Documentation, Safety.</summary>
    public string Category { get; set; } = "Warranty claim";
    /// <summary>Minor, Major, Critical. A safety complaint is always Critical.</summary>
    public string Severity { get; set; } = "Minor";
    public bool SafetyRelated { get; set; }
    public bool RegulatoryReportable { get; set; }
    public string? RegulatoryNotes { get; set; }
    public Guid? PartId { get; set; }
    public string? PartNumber { get; set; }
    public string? LotOrDateCode { get; set; }
    public int? QuantityAffected { get; set; }
    public decimal? ClaimAmount { get; set; }
    public string? VehicleInfo { get; set; }
    public string? Description { get; set; }
    public string? Containment { get; set; }
    public string? RootCause { get; set; }
    public string? Response { get; set; }
    public DateOnly ReceivedOn { get; set; }
    public DateOnly? ResponseDue { get; set; }
    public DateOnly? RespondedOn { get; set; }
    public Guid? NcrId { get; set; }
    public Guid? CapaId { get; set; }
    /// <summary>The NetSuite return authorization this complaint came from, when it came from NetSuite.</summary>
    public string? ErpReference { get; set; }
    /// <summary>Received, Investigating, Responded, Closed, Rejected.</summary>
    public string Status { get; set; } = "Received";
    public DateTime? ClosedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid CreatedById { get; set; }
    public string CreatedByName { get; set; } = "";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
}

/// <summary>A supplier on the approved supplier list. Codes are SUP-xxxx unless typed.</summary>
public class Supplier
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = "";
    public string CodeKey { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Commodity { get; set; }
    /// <summary>Material, Component, Outside process, Calibration lab, Test lab, Other.</summary>
    public string SupplierType { get; set; } = "Component";
    /// <summary>IATF 16949, ISO 9001, ISO/IEC 17025, None.</summary>
    public string Certification { get; set; } = "None";
    public DateOnly? CertificateExpires { get; set; }
    /// <summary>Low, Medium, High.</summary>
    public string Risk { get; set; } = "Medium";
    public string? ContactName { get; set; }
    public string? ContactEmail { get; set; }
    public string? Phone { get; set; }
    public string? Country { get; set; }
    public string? QualityRequirements { get; set; }
    public string? Notes { get; set; }
    /// <summary>Prospective, Approved, Conditional, Disqualified.</summary>
    public string Status { get; set; } = "Prospective";
    public string? StatusReason { get; set; }
    /// <summary>NetSuite vendor internal id, when the supplier is linked to NetSuite.</summary>
    public string? ErpId { get; set; }
    public DateTime? ErpSyncedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string CreatedByName { get; set; } = "";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
}

/// <summary>A supplier scorecard for one period. Score and rating are worked out by the server.</summary>
public class SupplierScorecard
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SupplierId { get; set; }
    public string Period { get; set; } = "";
    public decimal QualityPpm { get; set; }
    public decimal OnTimePercent { get; set; }
    /// <summary>1 (poor) to 10 (excellent).</summary>
    public int Responsiveness { get; set; }
    public int ScarCount { get; set; }
    public decimal Score { get; set; }
    public string Rating { get; set; } = "";
    public string? Comments { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string CreatedByName { get; set; } = "";
}

/// <summary>A supplier corrective action request, worked in stages. Numbers are SCAR-year-xxxx.</summary>
public class ScarRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public string NumberKey { get; set; } = "";
    public Guid SupplierId { get; set; }
    public string Title { get; set; } = "";
    public string Problem { get; set; } = "";
    public Guid? NcrId { get; set; }
    public Guid? PartId { get; set; }
    public string? PartNumber { get; set; }
    public int? QuantityAffected { get; set; }
    public DateOnly IssuedOn { get; set; }
    public DateOnly? ResponseDue { get; set; }
    public string? Containment { get; set; }
    public string? RootCause { get; set; }
    public string? CorrectiveAction { get; set; }
    public string? Verification { get; set; }
    /// <summary>Issued, Containment, Root cause, Corrective action, Verification, Closed, Escalated.</summary>
    public string Status { get; set; } = "Issued";
    public DateTime? ClosedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string CreatedByName { get; set; } = "";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
}

/// <summary>One MRB disposition on an NCR: how many pieces, what happens to them, and the customer approval when it is needed.</summary>
public class MrbDisposition
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid NcrId { get; set; }
    /// <summary>Use as is, Rework, Repair, Scrap, Return to supplier, Regrade.</summary>
    public string Disposition { get; set; } = "";
    public int Quantity { get; set; }
    public string Justification { get; set; } = "";
    public bool CustomerApprovalRequired { get; set; }
    public string? CustomerApprovalReference { get; set; }
    public string? Members { get; set; }
    /// <summary>Set once the disposition has been sent to NetSuite as an inventory adjustment or transfer.</summary>
    public string? ErpReference { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string CreatedByName { get; set; } = "";
}
