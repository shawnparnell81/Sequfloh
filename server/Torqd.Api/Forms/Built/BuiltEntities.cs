namespace Torqd.Api.Forms.Built;

public static class DesignStatus
{
    public const string Draft = "Draft";
    public const string Released = "Released";
    public const string Retired = "Retired";
}

/// <summary>
/// A form built in TORQ'D: its working definition (edited in the designer) and its controlled header. Releasing it makes a numbered version
/// with the Rev the person releasing types; records are always filled against a released version and keep it.
/// </summary>
public class FormDesign
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>The controlled Document ID (e.g. FRM-GEN-001). Typed by a person; checked against the format rules when released.</summary>
    public string? DocumentId { get; set; }
    public string Title { get; set; } = "";
    public string TitleKey { get; set; } = "";
    public string? Category { get; set; }
    public string? Description { get; set; }
    /// <summary>The built-in template this form was started from, if any.</summary>
    public string? LibraryKey { get; set; }
    /// <summary>The start of each record number (e.g. TRP gives TRP-2026-001). Blank uses the Document ID.</summary>
    public string? RecordPrefix { get; set; }
    public string Status { get; set; } = DesignStatus.Draft;
    /// <summary>The working definition (JSON) the designer edits. Released versions keep their own copy.</summary>
    public string DraftJson { get; set; } = "";
    /// <summary>The latest released version number (0 before the first release).</summary>
    public int CurrentVersion { get; set; }
    /// <summary>Revision of the latest released version.</summary>
    public string? Rev { get; set; }
    public DateTime? ReleasedAt { get; set; }
    public string? ApprovedByName { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByName { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
}

/// <summary>A released version of a built form. Never changed after release.</summary>
public class FormDesignVersion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DesignId { get; set; }
    public int Number { get; set; }
    public string DocumentId { get; set; } = "";
    public string Rev { get; set; } = "";
    public string Title { get; set; } = "";
    public string DefinitionJson { get; set; } = "";
    /// <summary>The revision history line: what changed in this revision, typed by the person releasing it.</summary>
    public string ChangeDescription { get; set; } = "";
    public DateTime ReleasedAt { get; set; } = DateTime.UtcNow;
    /// <summary>The person who signed the release (Approved By on the header).</summary>
    public string ApprovedByName { get; set; } = "";
    public Guid ApprovedByUserId { get; set; }
}

/// <summary>A record filled from a released version of a built form.</summary>
public class FormEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DesignId { get; set; }
    public Guid VersionId { get; set; }
    /// <summary>Prefix-Year-Sequence, e.g. TRP-2026-001.</summary>
    public string RecordNo { get; set; } = "";
    public string RecordPrefix { get; set; } = "";
    public int Year { get; set; }
    public int Seq { get; set; }
    public Guid? WorkOrderId { get; set; }
    public Guid? PartId { get; set; }
    public Guid? DrawingId { get; set; }
    /// <summary>The person's own reference (a lot, a serial, a date). Optional; never made up.</summary>
    public string? Reference { get; set; }
    /// <summary>The entered values and calculated results (JSON object of key to text; tables as JSON arrays of rows).</summary>
    public string DataJson { get; set; } = "{}";
    public string Status { get; set; } = Domain.FilledStatus.Draft;
    public DateTime? SubmittedAt { get; set; }
    public string? SubmittedByName { get; set; }
    public DateTime? SignedOffAt { get; set; }
    /// <summary>Set when a Validation or Development record is submitted. From then on nobody can edit, delete or reopen it.</summary>
    public DateTime? LockedAt { get; set; }
    public string? LockedByName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByName { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
}

/// <summary>One signature on a record: who, when, and what it means. Signing asks for the signer's password.</summary>
public class FormEntrySignature
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EntryId { get; set; }
    public string BlockKey { get; set; } = "";
    public string Label { get; set; } = "";
    public string Meaning { get; set; } = "";
    public Guid SignedByUserId { get; set; }
    public string SignedByName { get; set; } = "";
    public DateTime SignedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>The record's own history: every save, status move and signature, with who and when. Kept whether or not the audit trail is on.</summary>
public class FormEntryEvent
{
    public long Id { get; set; }
    public Guid EntryId { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    public string? UserName { get; set; }
    public string Action { get; set; } = "";
    public string? Detail { get; set; }
}
