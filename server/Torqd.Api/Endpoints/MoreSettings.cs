using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;

namespace Torqd.Api.Endpoints;

/// <summary>Readers for Admin · Settings · More settings. Unset values are the way the app already behaves.</summary>
public static class MoreSettings
{
    public static readonly string[] DateFormats = ["MM/DD/YYYY", "DD/MM/YYYY", "YYYY-MM-DD"];
    public static readonly string[] Landings = ["/", "/my-day", "/work-orders", "/quality", "/engineering", "/files", "/forms", "/time", "/reports", "/messages"];
    public static readonly string[] LandingLabels = ["Shop Floor", "My Day", "Work Orders", "Quality", "Engineering", "Files", "Forms", "Time", "Reports", "Messages"];

    public static async Task<Dictionary<string, object>> ReadAsync(TorqdDb db) => await AppSettingsEndpoints.ReadAsync(db, "more");

    public static bool On(Dictionary<string, object> s, string key) => s.TryGetValue(key, out var v) && v is true;

    public static async Task<bool> OnAsync(TorqdDb db, string key) => On(await ReadAsync(db), key);

    public static string Text(Dictionary<string, object> s, string key, string fallback)
        => s.TryGetValue(key, out var v) && v is string t && t.Length > 0 ? t : fallback;

    public static bool KnownZone(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        try { _ = TimeZoneInfo.FindSystemTimeZoneById(id.Trim()); return true; }
        catch { return false; }
    }

    /// <summary>Day-clock zone. Blank or unknown stays America/New_York, which is the clock the app uses today.</summary>
    public static async Task<TimeZoneInfo> ClockZoneAsync(TorqdDb db)
    {
        var s = await ReadAsync(db);
        var id = Text(s, "timeZone", "America/New_York");
        if (id == "America/New_York") return Eastern();
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch { return Eastern(); }
    }

    static TimeZoneInfo Eastern()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("America/New_York"); }
        catch { return TimeZoneInfo.Utc; }
    }

    public static async Task<string?> EmailDomainProblem(TorqdDb db, string email)
    {
        var s = await ReadAsync(db);
        var raw = s.TryGetValue("allowedDomains", out var v) ? v as string ?? "" : "";
        var domains = raw.Split([',', ';', ' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(d => d.Trim().TrimStart('@').ToLowerInvariant()).Where(d => d.Length > 0).ToHashSet();
        if (domains.Count == 0) return null;
        var at = email.LastIndexOf('@');
        var host = at >= 0 ? email[(at + 1)..].ToLowerInvariant() : "";
        return domains.Contains(host) ? null : "Use a work email in an allowed domain.";
    }
}

/// <summary>Work instructions a work order, inspection or repair profile may use. Off, anything that isn't archived, which is today's list.</summary>
public static class WiAvailable
{
    public static async Task<IQueryable<WorkInstruction>> Query(TorqdDb db)
    {
        var q = db.WorkInstructions.AsNoTracking();
        return await MoreSettings.OnAsync(db, "releasedInstructionsOnly")
            ? q.Where(w => w.Status == WiStatus.Released)
            : q.Where(w => w.Status != WiStatus.Archived);
    }
}
