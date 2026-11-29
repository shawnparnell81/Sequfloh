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

    public record Definition(string Key, string Group, string Label, string Description);

    public static readonly IReadOnlyList<Definition> Catalog = new List<Definition>
    {
        new(UsersView, "People", "See users", "Open the user list and user records."),
        new(UsersManage, "People", "Add and edit users", "Create users, change their details, roles and passwords."),
        new(UsersDelete, "People", "Delete users", "Remove a user record."),
        new(RolesManage, "People", "Manage roles and permissions", "Create, edit and delete roles and choose what each role can do."),
        new(AuditManage, "Admin", "Audit trail", "Turn the audit trail on or off and read it."),
        new(SettingsManage, "Admin", "System settings", "Change system-wide settings."),
    };

    public static readonly HashSet<string> Keys = Catalog.Select(p => p.Key).ToHashSet();
}
