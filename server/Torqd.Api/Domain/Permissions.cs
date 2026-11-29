namespace Torqd.Api.Domain;

/// <summary>
/// The catalog of capabilities the system can check. Roles are data: an Admin
/// creates them and picks which of these capabilities each role carries.
/// </summary>
public static class Permissions
{
    public const string UsersView = "users.view";
    public const string UsersManage = "users.manage";
    public const string UsersDelete = "users.delete";
    public const string RolesManage = "roles.manage";
    public const string AuditManage = "audit.manage";
    public const string SettingsManage = "settings.manage";
    public const string FilesView = "files.view";
    public const string FilesUpload = "files.upload";
    public const string FilesEdit = "files.edit";
    public const string FilesDelete = "files.delete";
    public const string FilesRelease = "files.release";
    public const string EngView = "engineering.view";
    public const string LinesManage = "lines.manage";
    public const string PartsEdit = "parts.edit";
    public const string PartsDelete = "parts.delete";
    public const string PartsLink = "parts.link";
    public const string DrawingsAdd = "drawings.add";
    public const string DrawingsEdit = "drawings.edit";
    public const string DrawingsRevise = "drawings.revise";
    public const string DrawingsDelete = "drawings.delete";
    public const string WiEdit = "wi.edit";
    public const string WiApprove = "wi.approve";
    public const string WiDelete = "wi.delete";

    public record Definition(string Key, string Group, string Label, string Description);

    public static readonly IReadOnlyList<Definition> Catalog = new List<Definition>
    {
        new(UsersView, "People", "See users", "Open the user list and user records."),
        new(UsersManage, "People", "Add and edit users", "Create users, change their details, roles and passwords."),
        new(UsersDelete, "People", "Delete users", "Remove a user record."),
        new(RolesManage, "People", "Manage roles and permissions", "Create, edit and delete roles and choose what each role can do."),
        new(AuditManage, "Admin", "Audit trail", "Turn the audit trail on or off and read it."),
        new(SettingsManage, "Admin", "System settings", "Change system-wide settings."),
        new(FilesView, "Files", "See and download files", "Browse folders, preview and download files, and export folders."),
        new(FilesUpload, "Files", "Upload and check out", "Upload files and folders, import zips, add versions, check files out and in, and create folders."),
        new(FilesEdit, "Files", "Rename and move", "Rename and move files and folders."),
        new(FilesDelete, "Files", "Delete files and folders", "Delete files, folders and everything inside them."),
        new(FilesRelease, "Files", "Release other people's check-outs", "Undo a check-out held by someone else."),
        new(EngView, "Engineering", "See engineering", "Open the Part Master, drawings, revision history and work instructions, and download their files."),
        new(LinesManage, "Engineering", "Manage product lines", "Add, rename, reorder, leave out and show product lines."),
        new(PartsEdit, "Engineering", "Add, edit and import parts", "Add parts, edit them inline, import parts files and move parts between lines."),
        new(PartsDelete, "Engineering", "Delete parts", "Delete a part, or every part in a product line."),
        new(PartsLink, "Engineering", "Link drawings to parts", "Link, change and unlink a part's drawing, and run Link drawings / Link parts."),
        new(DrawingsAdd, "Engineering", "Add and import drawings", "Add drawings one at a time or import a folder of drawing files."),
        new(DrawingsEdit, "Engineering", "Edit drawings", "Change a drawing's number, title and line, add redline markups, and check drawings out."),
        new(DrawingsRevise, "Engineering", "Revise and release drawings", "Add a revision with its file and set revisions released or superseded."),
        new(DrawingsDelete, "Engineering", "Delete drawings", "Delete a drawing with every revision and markup."),
        new(WiEdit, "Engineering", "Create and revise work instructions", "Add work instructions, revise them, submit them for approval, archive and restore."),
        new(WiApprove, "Engineering", "Approve work instructions", "Approve (sign) or reject a work instruction in review."),
        new(WiDelete, "Engineering", "Delete work instructions", "Delete a work instruction with every revision."),
    };

    public static readonly HashSet<string> Keys = Catalog.Select(p => p.Key).ToHashSet();
}
