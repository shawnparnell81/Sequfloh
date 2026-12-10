namespace Torqd.Api.Domain;

/// <summary>A product line. Parts are listed by line. Admin orders lines and can leave one out of the rail.</summary>
public class ProductLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    public string? Description { get; set; }
    /// <summary>Optional code used in automatic work order numbers, for example CSA in WO-VAL-CSA26-001. Blank: the number is WO-VAL-26-001. Never invented.</summary>
    public string? NumberCode { get; set; }
    public int SortOrder { get; set; }
    public bool IsHidden { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class Part
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductLineId { get; set; }
    /// <summary>As the company wrote it.</summary>
    public string PartNumber { get; set; } = "";
    /// <summary>Trimmed, case-insensitive copy so one part number exists once.</summary>
    public string PartKey { get; set; } = "";
    public string? Description { get; set; }
    /// <summary>The Drawing number column from the parts file (or typed), kept exactly as written. Used only when someone presses Link drawings.</summary>
    public string? DrawingNumber { get; set; }
    public string? Customer { get; set; }
    /// <summary>The part's UPC exactly as the company has it. Never made up; blank stays blank.</summary>
    public string? Upc { get; set; }
    public string? Notes { get; set; }
    /// <summary>The part's other numbers and details from the parts file (OR #, NAPA, Nissan VA, LINYI PN, Key Application ...), as JSON keyed by
    /// <see cref="PartNumbers"/>. Kept exactly as written; blanks are not stored.</summary>
    public string? Attributes { get; set; }
    /// <summary>Id of the record this came from in a data import, so the import can be run again without doubling anything.</summary>
    public Guid? SourceId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByName { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
}

/// <summary>A customer or retailer (O'Reilly Auto Parts, AutoZone, NAPA, ...). Admin adds more. Parts and orders pick from the list.</summary>
public class Customer
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsHidden { get; set; }
    /// <summary>The part-number fields that are this customer's own numbers (e.g. "orNumber" for O'Reilly), comma separated. A part imported
    /// with one of them filled in is tagged to this customer. Admin edits it on the customer list.</summary>
    public string? NumberFields { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class Drawing
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>As the engineer entered it. The system never changes it.</summary>
    public string DrawingNumber { get; set; } = "";
    /// <summary>Trimmed, upper-case copy: one drawing per number, and what Link drawings compares against.</summary>
    public string NumberKey { get; set; } = "";
    public string? Title { get; set; }
    /// <summary>Who the drawing is from, when someone set it (Jinbo, Sensen, or another name). Blank stays blank.</summary>
    public string? Vendor { get; set; }
    /// <summary>
    /// When the PDF already lives in <c>files</c> (a J project file), the drawing shows that file.
    /// The bytes stay on the file; the drawing does not keep a second copy. Cleared if the file is deleted.
    /// </summary>
    public Guid? SourceFileId { get; set; }
    public Guid? ProductLineId { get; set; }
    /// <summary>The drawing folder a person moved it into (none until someone does). Moving never touches the number, revisions or files.</summary>
    public Guid? FolderId { get; set; }
    /// <summary>Id of the source record when the drawing came in through a data import.</summary>
    public Guid? SourceId { get; set; }
    public Guid? CheckedOutById { get; set; }
    public string? CheckedOutByName { get; set; }
    public DateTime? CheckedOutAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByName { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
    public List<DrawingRevision> Revisions { get; set; } = new();
}

/// <summary>A folder for drawings, named exactly as the person typed it.</summary>
public class DrawingFolder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>The folder this one is inside (none for a top-level folder). Folders can be nested like the drawing folders on disk.</summary>
    public Guid? ParentId { get; set; }
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByName { get; set; }
}

public static class RevisionStatus
{
    public const string Draft = "Draft";
    public const string Released = "Released";
    public const string Superseded = "Superseded";
    public static readonly string[] All = [Draft, Released, Superseded];
}

/// <summary>One revision of a drawing: the file exactly as uploaded and the revision the engineer typed. Nothing is read from the file name.</summary>
public class DrawingRevision
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DrawingId { get; set; }
    /// <summary>Order the revisions were added in (1, 2, 3...). Internal; the revision people see is <see cref="Revision"/>.</summary>
    public int Seq { get; set; }
    public string Revision { get; set; } = "";
    public string Status { get; set; } = RevisionStatus.Draft;
    public string FileName { get; set; } = "";
    public string StorageKey { get; set; } = "";
    public string ContentType { get; set; } = "application/octet-stream";
    public long Size { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByName { get; set; }
    public DateTime? StatusChangedAt { get; set; }
    public string? StatusChangedByName { get; set; }
    public Guid? SourceId { get; set; }
}

/// <summary>A part's drawing. Made only by a person: by hand, or by pressing Link drawings and confirming the preview.</summary>
/// <summary>A customer a part is made for. A part can be for more than one customer; customers come from the Admin list.</summary>
/// <summary>A brand the parts are sold under. Admin keeps the list (none are made up); a part can be under several.</summary>
public class Brand
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsHidden { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class PartBrand
{
    public Guid PartId { get; set; }
    public Guid BrandId { get; set; }
    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
    public string? AddedByName { get; set; }
}

public class PartCustomer
{
    public Guid PartId { get; set; }
    public Guid CustomerId { get; set; }
    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
    public string? AddedByName { get; set; }
}

public class PartDrawingLink
{
    public Guid PartId { get; set; }
    public Guid DrawingId { get; set; }
    public DateTime LinkedAt { get; set; } = DateTime.UtcNow;
    public string? LinkedByName { get; set; }
    /// <summary>"manual", "drawing-number" (the Link drawings button) or "import" (a link that already existed in the source data).</summary>
    public string Method { get; set; } = "manual";
}

/// <summary>A redline mark on a separate layer over one page of a drawing revision. The drawing file is never touched.</summary>
public class Markup
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RevisionId { get; set; }
    public int Page { get; set; } = 1;
    /// <summary>pen, box or note.</summary>
    public string Kind { get; set; } = "pen";
    /// <summary>Points or box as fractions of the page (0-1), so marks stay put at any zoom.</summary>
    public string Geometry { get; set; } = "[]";
    public string Color { get; set; } = "#e0261b";
    public string? Text { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid? CreatedById { get; set; }
    public string? CreatedByName { get; set; }
}

public static class WiStatus
{
    public const string Draft = "Draft";
    public const string InReview = "In review";
    public const string Released = "Released";
    public const string Archived = "Archived";
}

/// <summary>A folder for work instructions, named exactly as the person typed it. A work instruction with no folder stays at the top of the list.</summary>
public class WorkInstructionFolder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>The folder this one is inside (none for a top-level folder).</summary>
    public Guid? ParentId { get; set; }
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByName { get; set; }
}

/// <summary>A work instruction saved as a file, with the company's own number and revisions.</summary>
public class WorkInstruction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public string NumberKey { get; set; } = "";
    public string Title { get; set; } = "";
    public Guid? ProductLineId { get; set; }
    /// <summary>The folder it sits in. Null means it stays at the top of Work instructions, as every existing one does until it is moved.</summary>
    public Guid? FolderId { get; set; }
    public string Status { get; set; } = WiStatus.Draft;
    public string? StatusBeforeArchive { get; set; }
    /// <summary>Optional, from the Admin dropdown list "Work instruction types". Blank unless someone picks one.</summary>
    public string? InstructionType { get; set; }
    /// <summary>Optional, from the Admin dropdown list "Document types". Blank unless someone picks one.</summary>
    public string? DocumentType { get; set; }
    public string? ApprovedByName { get; set; }
    public DateTime? ApprovedAt { get; set; }
    /// <summary>The approver's electronic signature: their name as they typed it, after re-entering their password.</summary>
    public string? ApprovalSignature { get; set; }
    /// <summary>What the signature means, e.g. "Approved for release".</summary>
    public string? ApprovalMeaning { get; set; }
    /// <summary>The revision that was signed.</summary>
    public string? ApprovedRevision { get; set; }
    public string? RejectedByName { get; set; }
    public string? RejectReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByName { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
    public List<WorkInstructionRevision> Revisions { get; set; } = new();
}

public class WorkInstructionRevision
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkInstructionId { get; set; }
    public int Seq { get; set; }
    public string Revision { get; set; } = "";
    public string FileName { get; set; } = "";
    public string StorageKey { get; set; } = "";
    public string ContentType { get; set; } = "application/octet-stream";
    public long Size { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByName { get; set; }
}

/// <summary>
/// The part numbers that make up a CSA assembly, and its cross numbers, as Shawn's CSA workbook has them.
/// One row per part. Values are kept exactly as written; blanks stay blank. Nothing here creates parts or drawing links.
/// </summary>
public class PartAssembly
{
    public Guid PartId { get; set; }
    public string? OreillyPn { get; set; }
    public string? NapaPn { get; set; }
    public string? NapaCaPn { get; set; }
    public string? NissanPn { get; set; }
    public string? NapaUsPn { get; set; }
    /// <summary>For CSA the SENSEN # is the drawing number.</summary>
    public string? SensenNumber { get; set; }
    /// <summary>Jinbo part number, or several separated by commas, exactly as written. Blank stays blank.</summary>
    public string? JinboPn { get; set; }
    public string? TopNutPn { get; set; }
    public string? SpringPn { get; set; }
    public string? SpringSeatPn { get; set; }
    public string? SpringRestPn { get; set; }
    public string? TopMountPn { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
}
