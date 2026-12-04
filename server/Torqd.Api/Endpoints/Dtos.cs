namespace Torqd.Api.Endpoints;

public record SetupRequest(string DisplayName, string Email, string Password, string RoleName);
public record LoginRequest(string Email, string Password);
public record UserSaveRequest(string DisplayName, string Email, bool IsActive, List<Guid>? RoleIds, string? Password, bool? MustChangePassword = null);
public record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public record RoleSaveRequest(string Name, string? Description, List<string>? Permissions, List<Guid>? TimeManagedRoleIds = null);
public record RoleCopyRequest(string Name, string? Description);
public record AuditSettingsRequest(bool Enabled);
public record AskRequest(string Question);

public static class Validate
{
    public static string? Email(string? email)
    {
        var e = (email ?? "").Trim();
        if (e.Length is < 3 or > 256 || !e.Contains('@') || e.StartsWith('@') || e.EndsWith('@')) return "Enter a valid email.";
        return null;
    }

    public static string? Password(string? password) =>
        (password ?? "").Length < 10 ? "Passwords need at least 10 characters." : null;

    public static string? Required(string? value, string label, int max) =>
        string.IsNullOrWhiteSpace(value) ? $"{label} is required." : value.Trim().Length > max ? $"{label} is too long." : null;

    public static IResult Problem(string message, int status = 400) => Results.Json(new { error = message }, statusCode: status);
}
