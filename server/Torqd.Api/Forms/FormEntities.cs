namespace Torqd.Api.Domain;

/// <summary>What a blank form is for. Validation, FAI and Development forms can be assigned to product lines, by a person only.</summary>
public static class FormKind
{
    public const string General = "general";
    public const string Validation = "validation";
    public const string Fai = "fai";
    /// <summary>Development documents. Can be assigned to product lines, by a person only, the same way Validation forms are.</summary>
    public const string Development = "development";
    /// <summary>Salt spray test reports. Like General, not assigned to product lines or work orders.</summary>
    public const string SaltSpray = "salt-spray";
    /// <summary>Supplier comparisons. Like General, not assigned to product lines or work orders.</summary>
    public const string Supplier = "supplier";
    public static readonly string[] All = [General, Validation, Fai, Development, SaltSpray, Supplier];
    public static bool Assignable(string k) => k is Validation or Fai or Development;
}

public static class FileScope
{
    /// <summary>Lives in the File Explorer.</summary>
    public const string Files = "files";
    /// <summary>Belongs to a work order (attachments and forms filled on the order).</summary>
    public const string WorkOrder = "wo";
    /// <summary>A blank form in the Forms library.</summary>
    public const string Form = "form";
    /// <summary>A filled form that isn't on a work order.</summary>
    public const string Filled = "filled";
    /// <summary>A file attached to a record filled from a built form.</summary>
    public const string Entry = "entry";
}

/// <summary>A blank form in the library. The file keeps the company's own name; filling always makes a copy.</summary>
public class FormTemplate
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    public string TitleKey { get; set; } = "";
    public string Kind { get; set; } = FormKind.General;
    /// <summary>The company's own grouping in the library, typed by people (e.g. a department). Optional.</summary>
    public string? Category { get; set; }
    public string? Description { get; set; }
    public Guid FileId { get; set; }
    public bool IsRetired { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByName { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
}

/// <summary>A validation, FAI or development form a person assigned to a product line. Nothing assigns forms on its own.</summary>
public class FormAssignment
{
    public Guid ProductLineId { get; set; }
    public Guid TemplateId { get; set; }
    public DateTime AssignedAt { get; set; } = DateTime.UtcNow;
    public string? AssignedByName { get; set; }
}

public static class FilledStatus
{
    public const string Draft = "Draft";
    public const string Submitted = "Submitted";
    public const string SignedOff = "Signed off";
}

/// <summary>A filled copy of a blank, saved alongside it in the library (and on its work order, if it has one).</summary>
public class FilledForm
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TemplateId { get; set; }
    public Guid FileId { get; set; }
    public Guid? WorkOrderId { get; set; }
    /// <summary>Whatever the person wants to call this filled copy (a lot, a serial, a date). Optional; never made up.</summary>
    public string? Reference { get; set; }
    public string Status { get; set; } = FilledStatus.Draft;
    /// <summary>The blank's version this copy started from.</summary>
    public int TemplateVersion { get; set; }
    /// <summary>Set when this copy was made from another filled copy (Copy to reuse).</summary>
    public Guid? CopiedFromId { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public string? SubmittedByName { get; set; }
    public DateTime? SignedOffAt { get; set; }
    public string? SignedOffByName { get; set; }
    public string? SignOffNote { get; set; }
    /// <summary>The File Explorer copy the person last saved this completed form to (the work order keeps its own link).</summary>
    public Guid? SavedFileId { get; set; }
    /// <summary>Set when a Validation or Development form is completed. From then on nobody can edit, delete, cancel or reopen it.</summary>
    public DateTime? LockedAt { get; set; }
    public string? LockedByName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByName { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
}
