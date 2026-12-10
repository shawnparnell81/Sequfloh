namespace Torqd.Api.Domain;

public class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public bool IsActive { get; set; } = true;
    /// <summary>When true, the person can only change their password until they set a new one.</summary>
    public bool MustChangePassword { get; set; }
    /// <summary>Optional. Blank for everyone until someone assigns a site. It does not limit access.</summary>
    public Guid? SiteId { get; set; }
    public DateTime? PhotoAt { get; set; }
    public string? Presence { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public List<UserRole> Roles { get; set; } = new();
}

/// <summary>A person's profile photo, kept apart from <see cref="User"/> so lists of people never load the picture.</summary>
public class UserPhoto
{
    public Guid UserId { get; set; }
    public byte[] Bytes { get; set; } = [];
    public string ContentType { get; set; } = "";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class Role
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public List<RolePermission> Permissions { get; set; } = new();
    public List<UserRole> Users { get; set; } = new();
    public List<RoleTimeScope> TimeScopes { get; set; } = new();
}

public class RolePermission
{
    public Guid RoleId { get; set; }
    public string Permission { get; set; } = "";
}

public class UserRole
{
    public Guid UserId { get; set; }
    public User? User { get; set; }
    public Guid RoleId { get; set; }
    public Role? Role { get; set; }
}

/// <summary>A role can see and manage time for people who have these other roles. Anyone with Manage everyone's time still sees all time.</summary>
public class RoleTimeScope
{
    public Guid RoleId { get; set; }
    public Role? Role { get; set; }
    public Guid TargetRoleId { get; set; }
    public Role? TargetRole { get; set; }
}

public class AppSetting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

public class AuditEntry
{
    public long Id { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    public Guid? UserId { get; set; }
    public string? UserName { get; set; }
    public string Action { get; set; } = "";
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string Summary { get; set; } = "";
    /// <summary>Field by field what changed, as JSON: [{"f":"Status","o":"Open","n":"Closed"}]. Null when there is nothing to list.</summary>
    public string? Changes { get; set; }
    /// <summary>Set when the record belongs to another record (a work order's crew or parts), so the parent's page shows it too.</summary>
    public string? ParentType { get; set; }
    public string? ParentId { get; set; }
}

public class Folder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? ParentId { get; set; }
    /// <summary>Exactly as the person typed it.</summary>
    public string Name { get; set; } = "";
    /// <summary>Lower-case copy used to stop two items with the same name in one folder (names are case-insensitive, like Windows).</summary>
    public string NameKey { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByName { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class StoredFile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? FolderId { get; set; }
    /// <summary>Set when the file belongs to a work order (a filled form or attachment). Such files live on the order, not in the File Explorer.</summary>
    public Guid? WorkOrderId { get; set; }
    /// <summary>Where the file lives: the File Explorer, a work order, the Forms library or a filled form. See <see cref="FileScope"/>.</summary>
    public string Scope { get; set; } = FileScope.Files;
    /// <summary>The work order, blank form or filled form the file belongs to (empty for Explorer files).</summary>
    public Guid? OwnerId { get; set; }
    /// <summary>Exactly as given by the company. The system never renames a file.</summary>
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    public string ContentType { get; set; } = "application/octet-stream";
    public long Size { get; set; }
    public int CurrentVersion { get; set; }
    /// <summary>For master files saved in place: counts completed editor sessions, so the document server gets a fresh copy next time without the version number moving.</summary>
    public int EditorRev { get; set; }
    public Guid? CheckedOutById { get; set; }
    public string? CheckedOutByName { get; set; }
    public DateTime? CheckedOutAt { get; set; }
    /// <summary>Archived files are kept with all versions but left out of the Explorer and search until restored.</summary>
    public DateTime? ArchivedAt { get; set; }
    public string? ArchivedByName { get; set; }
    /// <summary>Set when this file is a completed Validation or Development record. A locked file can't be changed, moved, renamed, replaced or deleted by anyone.</summary>
    public DateTime? LockedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByName { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
    public List<FileVersion> Versions { get; set; } = new();
}

public class FileVersion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FileId { get; set; }
    public int Number { get; set; }
    /// <summary>Internal storage key. Never shown or used as a file name.</summary>
    public string StorageKey { get; set; } = "";
    public long Size { get; set; }
    public string ContentType { get; set; } = "application/octet-stream";
    public string Sha256 { get; set; } = "";
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
    public Guid? UploadedById { get; set; }
    public string? UploadedByName { get; set; }
    public string? Note { get; set; }
}
