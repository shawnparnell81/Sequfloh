using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Services;

namespace Torqd.Api.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuth(this WebApplication app)
    {
        app.MapGet("/api/setup", async (TorqdDb db) => new { needed = !await db.Users.AnyAsync() });

        // First run only: creates the first account and a role the person names, carrying every permission.
        app.MapPost("/api/setup", async (SetupRequest req, TorqdDb db, IPasswordHasher<User> hasher, HttpContext http) =>
        {
            if (await db.Users.AnyAsync()) return Validate.Problem("Setup is already done.", 409);
            var err = Validate.Required(req.DisplayName, "Name", 120) ?? Validate.Email(req.Email)
                      ?? Validate.Password(req.Password) ?? Validate.Required(req.RoleName, "Role name", 80);
            if (err is not null) return Validate.Problem(err);

            var role = new Role { Name = req.RoleName.Trim(), Description = "Created during first-run setup." };
            role.Permissions = Permissions.Keys.Select(k => new RolePermission { RoleId = role.Id, Permission = k }).ToList();
            var user = new User { DisplayName = req.DisplayName.Trim(), Email = req.Email.Trim().ToLowerInvariant() };
            user.PasswordHash = hasher.HashPassword(user, req.Password);
            user.Roles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
            db.Roles.Add(role);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            await SignInAsync(http, user);
            return Results.Ok(new { id = user.Id });
        });

        app.MapPost("/api/auth/login", async (LoginRequest req, TorqdDb db, IPasswordHasher<User> hasher, HttpContext http) =>
        {
            var email = (req.Email ?? "").Trim().ToLowerInvariant();
            var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
            if (user is null || !user.IsActive ||
                hasher.VerifyHashedPassword(user, user.PasswordHash, req.Password ?? "") == PasswordVerificationResult.Failed)
                return Validate.Problem("Email or password is not right.", 401);
            await SignInAsync(http, user);
            return Results.Ok(new { id = user.Id });
        }).RequireRateLimiting("login");

        app.MapPost("/api/auth/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Ok();
        });

        app.MapGet("/api/me", async (CurrentUser current, TorqdDb db) =>
        {
            var u = await current.GetAsync();
            if (u is null) return Results.Unauthorized();
            var perms = await current.PermissionsAsync();
            var time = await TimeAccess.ForAsync(db, current);
            return Results.Ok(new { u.Id, u.DisplayName, u.Email, u.MustChangePassword, u.PhotoAt, u.Presence, permissions = perms.OrderBy(p => p), canManageTeamTime = time.CanManageTeam });
        });

        app.MapPost("/api/auth/change-password", async (ChangePasswordRequest req, CurrentUser current, TorqdDb db, IPasswordHasher<User> hasher) =>
        {
            var me = await current.GetAsync();
            if (me is null) return Results.Unauthorized();
            if (Validate.Password(req.NewPassword) is { } err) return Validate.Problem(err);
            if (req.NewPassword == req.CurrentPassword) return Validate.Problem("Choose a new password that is different from the current one.");
            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == me.Id);
            if (user is null || !user.IsActive) return Results.Unauthorized();
            if (hasher.VerifyHashedPassword(user, user.PasswordHash, req.CurrentPassword ?? "") == PasswordVerificationResult.Failed)
                return Validate.Problem("The current password is not right.");
            user.PasswordHash = hasher.HashPassword(user, req.NewPassword);
            user.MustChangePassword = false;
            user.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok();
        });
    }

    internal static bool AllowedDuringPasswordChange(PathString path) =>
        string.Equals(path.Value, "/api/me", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/api/setup")
        || path.StartsWithSegments("/api/company")
        || path.StartsWithSegments("/api/config")
        || string.Equals(path.Value, "/api/auth/change-password", StringComparison.OrdinalIgnoreCase)
        || string.Equals(path.Value, "/api/auth/logout", StringComparison.OrdinalIgnoreCase);

    internal static Task SignInAsync(HttpContext http, User user)
    {
        var identity = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.DisplayName),
        }, CookieAuthenticationDefaults.AuthenticationScheme);
        // Never persistent: the sign-in cookie is a browser-session cookie, so closing the browser always signs the person out.
        // "Remember me" on the sign-in page only remembers the email, in the browser.
        return http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity),
            new Microsoft.AspNetCore.Authentication.AuthenticationProperties { IsPersistent = false, AllowRefresh = true });
    }
}
