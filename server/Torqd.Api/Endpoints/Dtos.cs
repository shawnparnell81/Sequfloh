using System.Text.Json;
using System.Text.Json.Serialization;

namespace Torqd.Api.Endpoints;

public record SetupRequest(string DisplayName, string Email, string Password, string RoleName);
public record LoginRequest(string Email, string Password);

/// <summary>A site id that was present on the request, including an explicit null (no site). Missing means leave the current site alone.</summary>
public readonly struct OptionalSite
{
    public bool IsSet { get; init; }
    public Guid? Value { get; init; }
}

public sealed class OptionalSiteConverter : JsonConverter<OptionalSite>
{
    public override OptionalSite Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return new OptionalSite { IsSet = true, Value = null };
        return new OptionalSite { IsSet = true, Value = reader.GetGuid() };
    }

    public override void Write(Utf8JsonWriter writer, OptionalSite value, JsonSerializerOptions options)
    {
        if (value.Value is Guid id) writer.WriteStringValue(id);
        else writer.WriteNullValue();
    }
}

public record UserSaveRequest(string DisplayName, string Email, bool IsActive, List<Guid>? RoleIds, string? Password, bool? MustChangePassword = null, [property: JsonConverter(typeof(OptionalSiteConverter))] OptionalSite SiteId = default);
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

/// <summary>Compares the last-updated time the person had when they opened the form with the one on the record, so a later save by someone else is refused.</summary>
public static class StaleSave
{
    public const string Message = "Someone saved this form since you opened it. Reload to see their changes.";

    public static IResult? IfStale(DateTime? sent, DateTime current) =>
        sent is { } t && t.ToUniversalTime().Ticks / TimeSpan.TicksPerMillisecond != current.ToUniversalTime().Ticks / TimeSpan.TicksPerMillisecond
            ? Validate.Problem(Message, 409)
            : null;
}
