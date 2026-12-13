using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Services;

namespace Torqd.Api.Endpoints;

public record InviteSave(string DisplayName, string Email, List<Guid>? RoleIds, int? Days);
public record InviteAccept(string? Password);

/// <summary>
/// Invite by email: Admin enters the person's name, email and roles. With SMTP set up the link is emailed; either way Admin gets
/// the link to copy and send any way they like. The person picks their own password from the link. Free: no paid service.
/// </summary>
public static class InviteEndpoints
{
    public const int DefaultDays = 7;

    static string Link(AppOptions app, HttpRequest req, string token) => $"{app.BaseUrl(req)}/invite/{token}";

    static async Task<(bool Emailed, string? Error)> TryEmailAsync(IEmailSender email, UserInvite inv, string link, string? from, CancellationToken ct)
    {
        if (!email.Configured) return (false, null);
        try
        {
            var body = $"Hello {inv.DisplayName},\n\n{from ?? "Your administrator"} has invited you to TORQ'D.\n\nOpen this link to choose your password and sign in:\n{link}\n\nThe link works until {DateFormats.DateTime(inv.ExpiresAt)} (UTC) and only once.\n";
            await email.SendAsync([inv.Email], "You're invited to TORQ'D", body, null, ct);
            return (true, null);
        }
        catch (Exception e) { return (false, $"The email couldn't be sent ({e.GetType().Name}). Copy the link instead."); }
    }

    static object Dto(UserInvite i, DateTime now) => new
    {
        i.Id, i.Email, i.DisplayName, i.ExpiresAt, i.CreatedAt, i.CreatedByName, i.EmailedAt, i.AcceptedAt, i.RevokedAt,
        status = i.AcceptedAt is not null ? "Accepted" : i.RevokedAt is not null ? "Turned off" : i.ExpiresAt <= now ? "Expired" : "Waiting",
    };

    public static void MapInvites(this WebApplication app)
    {
        var g = app.MapGroup("/api/users/invites");

        g.MapGet("", async (TorqdDb db) =>
        {
            var now = DateTime.UtcNow;
            var list = await db.UserInvites.AsNoTracking().OrderByDescending(i => i.CreatedAt).Take(200).ToListAsync();
            return Results.Ok(list.Select(i => Dto(i, now)));
        }).RequireAny(Permissions.UsersManage);

        g.MapPost("", async (InviteSave req, TorqdDb db, CurrentUser current, IEmailSender email, IOptions<AppOptions> appo, HttpRequest http, AuditTrail audit, CancellationToken ct) =>
        {
            var err = Validate.Required(req.DisplayName, "Name", 120) ?? Validate.Email(req.Email);
            if (err is not null) return Validate.Problem(err);
            var addr = req.Email.Trim().ToLowerInvariant();
            if (await MoreSettings.EmailDomainProblem(db, addr) is { } domain) return Validate.Problem(domain);
            if (await db.Users.AnyAsync(u => u.Email == addr, ct)) return Validate.Problem("Someone already uses that email.", 409);
            var roleIds = await PeopleEndpoints.ValidRoleIds(db, req.RoleIds);
            if (roleIds is null) return Validate.Problem("One of the chosen roles doesn't exist.");
            var days = req.Days ?? DefaultDays;
            if (days is < 1 or > 30) return Validate.Problem("An invite can last 1 to 30 days.");
            var now = DateTime.UtcNow;
            // A new invite for the same address replaces any that's still waiting.
            foreach (var old in await db.UserInvites.Where(i => i.Email == addr && i.AcceptedAt == null && i.RevokedAt == null).ToListAsync(ct)) old.RevokedAt = now;
            var me = await current.GetAsync();
            var token = LinkTokens.New();
            var inv = new UserInvite { Email = addr, DisplayName = req.DisplayName.Trim(), RoleIds = string.Join(",", roleIds), TokenHash = LinkTokens.Hash(token), ExpiresAt = now.AddDays(days), CreatedByName = me?.DisplayName };
            db.UserInvites.Add(inv);
            await db.SaveChangesAsync(ct);
            var link = Link(appo.Value, http, token);
            var (sent, sendError) = await TryEmailAsync(email, inv, link, me?.DisplayName, ct);
            if (sent) { inv.EmailedAt = DateTime.UtcNow; await db.SaveChangesAsync(ct); }
            await audit.RecordAsync("create", "invite", inv.Id.ToString(), $"Invited {inv.DisplayName} ({inv.Email})");
            return Results.Ok(new { invite = Dto(inv, now), link, emailed = sent, emailConfigured = email.Configured, emailError = sendError });
        }).RequireAny(Permissions.UsersManage);

        // A fresh link (the old one stops working), emailed again when email is set up.
        g.MapPost("/{id:guid}/resend", async (Guid id, TorqdDb db, CurrentUser current, IEmailSender email, IOptions<AppOptions> appo, HttpRequest http, CancellationToken ct) =>
        {
            var inv = await db.UserInvites.FirstOrDefaultAsync(i => i.Id == id, ct);
            if (inv is null) return Results.NotFound();
            if (inv.AcceptedAt is not null) return Validate.Problem("This invite was already used.", 409);
            var token = LinkTokens.New();
            inv.TokenHash = LinkTokens.Hash(token); inv.RevokedAt = null; inv.ExpiresAt = DateTime.UtcNow.AddDays(DefaultDays);
            await db.SaveChangesAsync(ct);
            var link = Link(appo.Value, http, token);
            var (sent, sendError) = await TryEmailAsync(email, inv, link, (await current.GetAsync())?.DisplayName, ct);
            if (sent) { inv.EmailedAt = DateTime.UtcNow; await db.SaveChangesAsync(ct); }
            return Results.Ok(new { invite = Dto(inv, DateTime.UtcNow), link, emailed = sent, emailConfigured = email.Configured, emailError = sendError });
        }).RequireAny(Permissions.UsersManage);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var inv = await db.UserInvites.FirstOrDefaultAsync(i => i.Id == id);
            if (inv is null) return Results.NotFound();
            if (inv.AcceptedAt is null && inv.RevokedAt is null) { inv.RevokedAt = DateTime.UtcNow; await db.SaveChangesAsync(); }
            await audit.RecordAsync("edit", "invite", id.ToString(), $"Turned off the invite for {inv.Email}");
            return Results.NoContent();
        }).RequireAny(Permissions.UsersManage);

        // ---------- Public: opening the link ----------
        app.MapGet("/api/invites/{token}", async (string token, TorqdDb db) =>
        {
            var inv = await FindOpenAsync(db, token);
            return inv is null ? Validate.Problem("This invite link isn't valid any more. Ask your administrator for a new one.", 404)
                : Results.Ok(new { inv.DisplayName, inv.Email, inv.ExpiresAt });
        }).RequireRateLimiting("login");

        app.MapPost("/api/invites/{token}/accept", async (string token, InviteAccept req, TorqdDb db, IPasswordHasher<User> hasher, HttpContext http, AuditTrail audit) =>
        {
            var inv = await FindOpenAsync(db, token);
            if (inv is null) return Validate.Problem("This invite link isn't valid any more. Ask your administrator for a new one.", 404);
            if (Validate.Password(req.Password) is { } err) return Validate.Problem(err);
            if (await MoreSettings.EmailDomainProblem(db, inv.Email) is { } domain) return Validate.Problem(domain);
            if (await db.Users.AnyAsync(u => u.Email == inv.Email)) return Validate.Problem("Someone already uses that email.", 409);
            var roleIds = inv.RoleIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse).ToList();
            var existing = await db.Roles.Where(r => roleIds.Contains(r.Id)).Select(r => r.Id).ToListAsync();
            var user = new User { DisplayName = inv.DisplayName, Email = inv.Email };
            user.PasswordHash = hasher.HashPassword(user, req.Password!);
            foreach (var r in existing) user.Roles.Add(new UserRole { UserId = user.Id, RoleId = r });
            db.Users.Add(user);
            inv.AcceptedAt = DateTime.UtcNow; inv.UserId = user.Id;
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "user", user.Id.ToString(), $"{user.DisplayName} joined from an invite");
            await AuthEndpoints.SignInAsync(http, user);
            return Results.Ok(new { id = user.Id });
        }).RequireRateLimiting("login");
    }

    static async Task<UserInvite?> FindOpenAsync(TorqdDb db, string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 100) return null;
        var hash = LinkTokens.Hash(token);
        var now = DateTime.UtcNow;
        return await db.UserInvites.FirstOrDefaultAsync(i => i.TokenHash == hash && i.AcceptedAt == null && i.RevokedAt == null && i.ExpiresAt > now);
    }
}
