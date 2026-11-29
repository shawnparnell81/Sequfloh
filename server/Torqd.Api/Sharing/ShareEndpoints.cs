using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Files;
using Torqd.Api.Reports;
using Torqd.Api.Services;

namespace Torqd.Api.Sharing;

public record ShareCreate(string Kind, Guid TargetId, int? Days, bool SignedInOnly, string? Note);

/// <summary>
/// Share: an expiring link to one Explorer file or one saved report. Making a link needs files.share or reports.share;
/// opening it shows only that one item (download, or the report's print layout with Excel and CSV). Links can be turned off early.
/// </summary>
public static class ShareEndpoints
{
    public const int MaxDays = 30;

    static string Perm(string kind) => kind == ShareKind.Report ? Permissions.ReportsShare : Permissions.FilesShare;

    static object Dto(ShareLink s, DateTime now) => new
    {
        s.Id, s.Kind, s.TargetId, s.ExpiresAt, s.SignedInOnly, s.Note, s.CreatedAt, s.CreatedByName, s.RevokedAt, s.RevokedByName, s.Opens, s.LastOpenedAt,
        status = s.RevokedAt is not null ? "Turned off" : s.ExpiresAt <= now ? "Expired" : "Active",
    };

    public static void MapSharing(this WebApplication app)
    {
        var g = app.MapGroup("/api/shares");

        g.MapGet("", async (string kind, Guid targetId, TorqdDb db, CurrentUser current) =>
        {
            if (kind is not (ShareKind.File or ShareKind.Report)) return Validate.Problem("Unknown kind.");
            if (!(await current.PermissionsAsync()).Contains(Perm(kind))) return Results.Forbid();
            var now = DateTime.UtcNow;
            var list = await db.ShareLinks.AsNoTracking().Where(s => s.Kind == kind && s.TargetId == targetId).OrderByDescending(s => s.CreatedAt).ToListAsync();
            return Results.Ok(list.Select(s => Dto(s, now)));
        }).RequireAny(Permissions.FilesShare, Permissions.ReportsShare);

        g.MapPost("", async (ShareCreate req, TorqdDb db, CurrentUser current, IOptions<AppOptions> appo, HttpRequest http, AuditTrail audit) =>
        {
            if (req.Kind is not (ShareKind.File or ShareKind.Report)) return Validate.Problem("Pick a file or a report to share.");
            if (!(await current.PermissionsAsync()).Contains(Perm(req.Kind))) return Results.Forbid();
            var days = req.Days ?? 7;
            if (days is < 1 or > MaxDays) return Validate.Problem($"A link can last 1 to {MaxDays} days.");
            if ((req.Note?.Length ?? 0) > 300) return Validate.Problem("The note is too long.");
            string name;
            if (req.Kind == ShareKind.File)
            {
                var f = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == req.TargetId && x.Scope == FileScope.Files);
                if (f is null) return Results.NotFound();
                if (f.ArchivedAt is not null) return Validate.Problem("Restore the file before sharing it.", 409);
                name = f.Name;
            }
            else
            {
                var r = await db.SavedReports.AsNoTracking().FirstOrDefaultAsync(x => x.Id == req.TargetId);
                if (r is null) return Results.NotFound();
                name = $"{ReportKind.Label(r.Kind)} {r.Seq}";
            }
            var me = await current.GetAsync();
            var token = LinkTokens.New();
            var s = new ShareLink { Kind = req.Kind, TargetId = req.TargetId, TokenHash = LinkTokens.Hash(token), ExpiresAt = DateTime.UtcNow.AddDays(days), SignedInOnly = req.SignedInOnly,
                Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim(), CreatedById = me?.Id, CreatedByName = me?.DisplayName };
            db.ShareLinks.Add(s);
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "share", s.Id.ToString(), $"Shared {name} until {DateFormats.Day(s.ExpiresAt)}");
            return Results.Ok(new { share = Dto(s, DateTime.UtcNow), link = $"{appo.Value.BaseUrl(http)}/share/{token}" });
        }).RequireAny(Permissions.FilesShare, Permissions.ReportsShare);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var s = await db.ShareLinks.FirstOrDefaultAsync(x => x.Id == id);
            if (s is null) return Results.NotFound();
            if (!(await current.PermissionsAsync()).Contains(Perm(s.Kind))) return Results.Forbid();
            if (s.RevokedAt is null) { s.RevokedAt = DateTime.UtcNow; s.RevokedByName = (await current.GetAsync())?.DisplayName; await db.SaveChangesAsync(); }
            await audit.RecordAsync("edit", "share", id.ToString(), "Turned off a share link");
            return Results.NoContent();
        }).RequireAny(Permissions.FilesShare, Permissions.ReportsShare);

        // ---------- Opening a link (no TORQ'D account needed unless the link says so) ----------
        var p = app.MapGroup("/api/share/{token}");

        p.MapGet("", async (string token, TorqdDb db, HttpContext http) =>
        {
            var (s, problem) = await OpenAsync(db, token, http, count: true);
            if (s is null) return problem!;
            if (s.Kind == ShareKind.File)
            {
                var f = await db.Files.AsNoTracking().FirstAsync(x => x.Id == s.TargetId);
                return Results.Ok(new { kind = s.Kind, s.ExpiresAt, s.Note, sharedBy = s.CreatedByName, file = new { f.Name, f.Size, f.CurrentVersion, f.UpdatedAt } });
            }
            var r = await db.SavedReports.AsNoTracking().FirstAsync(x => x.Id == s.TargetId);
            return Results.Ok(new { kind = s.Kind, s.ExpiresAt, s.Note, sharedBy = s.CreatedByName, report = await ReportEndpoints.DetailAsync(db, r) });
        }).RequireRateLimiting("login");

        p.MapGet("/download", async (string token, string? format, TorqdDb db, IFileStore store, HttpContext http, CancellationToken ct) =>
        {
            var (s, problem) = await OpenAsync(db, token, http, count: false);
            if (s is null) return problem!;
            if (s.Kind == ShareKind.File)
            {
                var f = await db.Files.AsNoTracking().FirstAsync(x => x.Id == s.TargetId, ct);
                var v = await db.FileVersions.AsNoTracking().Where(x => x.FileId == f.Id).OrderByDescending(x => x.Number).FirstAsync(ct);
                return Results.File(await store.OpenReadAsync(v.StorageKey, ct), f.ContentType, f.Name);
            }
            var r = await db.SavedReports.AsNoTracking().FirstAsync(x => x.Id == s.TargetId, ct);
            var (bytes, type, name) = await ReportEndpoints.ExportAsync(db, r, format == "csv" ? "csv" : "xlsx");
            return Results.File(bytes, type, name);
        }).RequireRateLimiting("login");
    }

    /// <summary>Finds a live link. An archived or deleted file, or a deleted report, closes its links.</summary>
    static async Task<(ShareLink?, IResult?)> OpenAsync(TorqdDb db, string token, HttpContext http, bool count)
    {
        var gone = Validate.Problem("This link isn't valid any more. Ask the person who shared it for a new one.", 404);
        if (string.IsNullOrWhiteSpace(token) || token.Length > 100) return (null, gone);
        var hash = LinkTokens.Hash(token);
        var now = DateTime.UtcNow;
        var s = await db.ShareLinks.FirstOrDefaultAsync(x => x.TokenHash == hash && x.RevokedAt == null && x.ExpiresAt > now);
        if (s is null) return (null, gone);
        var alive = s.Kind == ShareKind.File
            ? await db.Files.AnyAsync(f => f.Id == s.TargetId && f.Scope == FileScope.Files && f.ArchivedAt == null)
            : await db.SavedReports.AnyAsync(r => r.Id == s.TargetId);
        if (!alive) return (null, gone);
        if (s.SignedInOnly && http.User.Identity?.IsAuthenticated != true) return (null, Validate.Problem("Sign in to TORQ'D to open this link.", 401));
        if (count) { s.Opens++; s.LastOpenedAt = now; await db.SaveChangesAsync(); }
        return (s, null);
    }
}
