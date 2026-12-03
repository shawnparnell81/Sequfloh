using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Services;

namespace Torqd.Api.Endpoints;

public record CompanySettingsRequest(string? Name, string? Color, string? Mode);

/// <summary>
/// Admin · Company: the company name, a logo, the main color and light or dark mode. Every value is blank by default, and blank means
/// the app looks exactly as it does without them (the TORQ'D wordmark, the petrol-teal color, light mode).
/// </summary>
public static partial class CompanyEndpoints
{
    public const string NameKey = "company.name", ColorKey = "company.color", ModeKey = "company.mode", LogoKey = "company.logo", LogoTypeKey = "company.logoType", LogoAtKey = "company.logoAt";
    public const int LogoMax = 1024 * 1024;
    static readonly string[] Keys = [NameKey, ColorKey, ModeKey, LogoKey, LogoTypeKey, LogoAtKey];

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")] private static partial Regex HexColor();

    static async Task<Dictionary<string, string>> ReadAsync(TorqdDb db, bool withLogo = false)
    {
        var keys = withLogo ? Keys : Keys.Where(k => k != LogoKey).ToArray();
        return await db.Settings.AsNoTracking().Where(s => keys.Contains(s.Key)).ToDictionaryAsync(s => s.Key, s => s.Value);
    }

    static object View(Dictionary<string, string> s) => new
    {
        name = s.GetValueOrDefault(NameKey) is { Length: > 0 } n ? n : null,
        color = s.GetValueOrDefault(ColorKey) is { Length: > 0 } c ? c : null,
        mode = s.GetValueOrDefault(ModeKey) == "dark" ? "dark" : "light",
        logo = s.GetValueOrDefault(LogoAtKey) is { Length: > 0 } at ? at : null,
    };

    static void Set(TorqdDb db, Dictionary<string, AppSetting> rows, string key, string? value)
    {
        if (rows.TryGetValue(key, out var row)) { if (string.IsNullOrEmpty(value)) db.Settings.Remove(row); else row.Value = value; }
        else if (!string.IsNullOrEmpty(value)) db.Settings.Add(new AppSetting { Key = key, Value = value });
    }

    /// <summary>The image type from the file's first bytes. PNG, JPG, GIF and WebP only, so nothing in the logo can run as a page.</summary>
    public static string? ImageType(byte[] b) =>
        b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 ? "image/png"
        : b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF ? "image/jpeg"
        : b.Length > 6 && b[0] == 'G' && b[1] == 'I' && b[2] == 'F' && b[3] == '8' ? "image/gif"
        : b.Length > 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P' ? "image/webp"
        : null;

    public static void MapCompany(this WebApplication app)
    {
        // Anonymous: the sign-in page shows the name and logo too. Holds nothing private.
        app.MapGet("/api/company", async (TorqdDb db, HttpContext c) => { c.Response.Headers.CacheControl = "no-store"; return Results.Ok(View(await ReadAsync(db))); });
        app.MapGet("/api/company/logo", async (TorqdDb db, HttpContext c) =>
        {
            var s = await ReadAsync(db, withLogo: true);
            if (s.GetValueOrDefault(LogoKey) is not { Length: > 0 } b64 || s.GetValueOrDefault(LogoTypeKey) is not { Length: > 0 } type) return Results.NotFound();
            c.Response.Headers.CacheControl = "public, max-age=86400";
            c.Response.Headers["X-Content-Type-Options"] = "nosniff";
            return Results.File(Convert.FromBase64String(b64), type);
        });

        app.MapPut("/api/admin/company", async (CompanySettingsRequest req, TorqdDb db, AuditTrail audit) =>
        {
            var name = req.Name?.Trim();
            if (name is { Length: > 120 }) return Validate.Problem("Keep the company name to 120 characters.");
            var color = req.Color?.Trim();
            if (!string.IsNullOrEmpty(color) && !HexColor().IsMatch(color)) return Validate.Problem("Pick a color like #1f4e5a.");
            var mode = req.Mode is "dark" ? "dark" : null;
            var rows = await db.Settings.Where(s => s.Key == NameKey || s.Key == ColorKey || s.Key == ModeKey).ToDictionaryAsync(s => s.Key);
            Set(db, rows, NameKey, name); Set(db, rows, ColorKey, string.IsNullOrEmpty(color) ? null : color.ToLowerInvariant()); Set(db, rows, ModeKey, mode);
            await db.SaveChangesAsync();
            await audit.RecordAsync("setting", "company", NameKey, "Changed the company settings");
            return Results.Ok(View(await ReadAsync(db)));
        }).RequireAny(Permissions.SettingsManage);

        app.MapPost("/api/admin/company/logo", async (HttpRequest request, TorqdDb db, AuditTrail audit, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) return Validate.Problem("Send the logo as a form upload.");
            var file = (await request.ReadFormAsync(ct)).Files.GetFile("file");
            if (file is null) return Validate.Problem("Choose a logo.");
            if (file.Length > LogoMax) return Validate.Problem("The logo can be up to 1 MB.");
            using var ms = new MemoryStream();
            await file.CopyToAsync(ms, ct);
            var bytes = ms.ToArray();
            if (ImageType(bytes) is not { } type) return Validate.Problem("The logo must be a PNG, JPG, GIF or WebP image.");
            var rows = await db.Settings.Where(s => s.Key == LogoKey || s.Key == LogoTypeKey || s.Key == LogoAtKey).ToDictionaryAsync(s => s.Key, ct);
            Set(db, rows, LogoKey, Convert.ToBase64String(bytes)); Set(db, rows, LogoTypeKey, type); Set(db, rows, LogoAtKey, DateTime.UtcNow.Ticks.ToString());
            await db.SaveChangesAsync(ct);
            await audit.RecordAsync("setting", "company", LogoKey, "Uploaded the company logo");
            return Results.Ok(View(await ReadAsync(db)));
        }).RequireAny(Permissions.SettingsManage);

        app.MapDelete("/api/admin/company/logo", async (TorqdDb db, AuditTrail audit) =>
        {
            var rows = await db.Settings.Where(s => s.Key == LogoKey || s.Key == LogoTypeKey || s.Key == LogoAtKey).ToListAsync();
            db.Settings.RemoveRange(rows);
            await db.SaveChangesAsync();
            await audit.RecordAsync("setting", "company", LogoKey, "Removed the company logo");
            return Results.Ok(View(await ReadAsync(db)));
        }).RequireAny(Permissions.SettingsManage);
    }
}
