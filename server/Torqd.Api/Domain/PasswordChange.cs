namespace Torqd.Api.Domain;

/// <summary>
/// These two accounts already have their passwords and are never asked to change them.
/// </summary>
public static class PasswordChange
{
    public static bool IsExempt(string? email)
    {
        var e = (email ?? "").Trim().ToLowerInvariant();
        return e is "admin@torqd.com" or "sparnell@dm-access.com";
    }

    public static bool FlagFor(string? email, bool requested) => requested && !IsExempt(email);
}
