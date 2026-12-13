using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Services;

namespace Torqd.Api.Endpoints;

public static class PeopleEndpoints
{
    public static void MapPeople(this WebApplication app)
    {
        app.MapGet("/api/permissions", () => Permissions.Catalog.Where(p => !Permissions.HiddenFromCatalog.Contains(p.Key)))
            .RequireAny(Permissions.RolesManage, Permissions.UsersManage, Permissions.UsersView);

        // ---------- Users ----------
        var users = app.MapGroup("/api/users");

        users.MapGet("/", async (TorqdDb db) =>
        {
            var sites = await db.Sites.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name);
            var list = await db.Users.AsNoTracking().Include(u => u.Roles).ThenInclude(r => r.Role).OrderBy(u => u.DisplayName).ToListAsync();
            return Results.Ok(list.Select(u => UserDto(u, u.SiteId is { } sid && sites.TryGetValue(sid, out var n) ? n : null)));
        }).RequireAny(Permissions.UsersView, Permissions.UsersManage);

        users.MapGet("/{id:guid}", async (Guid id, TorqdDb db) =>
        {
            var u = await db.Users.AsNoTracking().Include(x => x.Roles).ThenInclude(r => r.Role).FirstOrDefaultAsync(x => x.Id == id);
            if (u is null) return Results.NotFound();
            var site = u.SiteId is { } sid ? await db.Sites.AsNoTracking().Where(s => s.Id == sid).Select(s => s.Name).FirstOrDefaultAsync() : null;
            return Results.Ok(UserDto(u, site));
        }).RequireAny(Permissions.UsersView, Permissions.UsersManage);

        users.MapPost("/", async (UserSaveRequest req, TorqdDb db, IPasswordHasher<User> hasher, AuditTrail audit) =>
        {
            var err = Validate.Required(req.DisplayName, "Name", 120) ?? Validate.Email(req.Email) ?? Validate.Password(req.Password);
            if (err is not null) return Validate.Problem(err);
            var email = req.Email.Trim().ToLowerInvariant();
            if (await MoreSettings.EmailDomainProblem(db, email) is { } domain) return Validate.Problem(domain);
            if (await db.Users.AnyAsync(u => u.Email == email)) return Validate.Problem("That email is already in use.", 409);
            var roleIds = await ValidRoleIds(db, req.RoleIds);
            if (roleIds is null) return Validate.Problem("One of the chosen roles doesn't exist.");

            if (req.SiteId.IsSet && await Work.SiteEndpoints.CheckAsync(db, req.SiteId.Value) is { } siteErr) return Validate.Problem(siteErr);
            var user = new User { DisplayName = req.DisplayName.Trim(), Email = email, IsActive = req.IsActive, MustChangePassword = PasswordChange.FlagFor(email, req.MustChangePassword ?? true), SiteId = req.SiteId.IsSet ? req.SiteId.Value : null };
            user.PasswordHash = hasher.HashPassword(user, req.Password!);
            user.Roles = roleIds.Select(r => new UserRole { UserId = user.Id, RoleId = r }).ToList();
            db.Users.Add(user);
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "user", user.Id.ToString(), $"Added user {user.DisplayName} ({user.Email})");
            return Results.Created($"/api/users/{user.Id}", new { id = user.Id });
        }).RequireAny(Permissions.UsersManage);

        users.MapPut("/{id:guid}", async (Guid id, UserSaveRequest req, TorqdDb db, IPasswordHasher<User> hasher, AuditTrail audit) =>
        {
            var user = await db.Users.Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == id);
            if (user is null) return Results.NotFound();
            var err = Validate.Required(req.DisplayName, "Name", 120) ?? Validate.Email(req.Email)
                      ?? (string.IsNullOrEmpty(req.Password) ? null : Validate.Password(req.Password));
            if (err is not null) return Validate.Problem(err);
            var email = req.Email.Trim().ToLowerInvariant();
            if (await MoreSettings.EmailDomainProblem(db, email) is { } domain) return Validate.Problem(domain);
            if (await db.Users.AnyAsync(u => u.Email == email && u.Id != id)) return Validate.Problem("That email is already in use.", 409);
            var roleIds = await ValidRoleIds(db, req.RoleIds);
            if (roleIds is null) return Validate.Problem("One of the chosen roles doesn't exist.");

            if (req.SiteId.IsSet && await Work.SiteEndpoints.CheckAsync(db, req.SiteId.Value) is { } siteErr) return Validate.Problem(siteErr);
            user.DisplayName = req.DisplayName.Trim();
            user.Email = email;
            user.IsActive = req.IsActive;
            if (req.SiteId.IsSet) user.SiteId = req.SiteId.Value;
            user.UpdatedAt = DateTime.UtcNow;
            if (!string.IsNullOrEmpty(req.Password)) user.PasswordHash = hasher.HashPassword(user, req.Password);
            if (req.MustChangePassword is bool flagged) user.MustChangePassword = PasswordChange.FlagFor(email, flagged);
            else if (!string.IsNullOrEmpty(req.Password)) user.MustChangePassword = PasswordChange.FlagFor(email, true);
            else user.MustChangePassword = PasswordChange.FlagFor(email, user.MustChangePassword);
            db.UserRoles.RemoveRange(user.Roles.Where(r => !roleIds.Contains(r.RoleId)));
            foreach (var r in roleIds.Where(r => user.Roles.All(x => x.RoleId != r)))
                db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = r });

            var blocked = await SaveKeepingAnAdmin(db);
            if (blocked is not null) return blocked;
            await audit.RecordAsync("edit", "user", user.Id.ToString(), $"Edited user {user.DisplayName}");
            return Results.Ok(new { id = user.Id });
        }).RequireAny(Permissions.UsersManage);

        users.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var me = await current.GetAsync();
            if (me!.Id == id) return Validate.Problem("You can't delete your own account.", 409);
            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (user is null) return Results.NotFound();
            db.Users.Remove(user);
            var blocked = await SaveKeepingAnAdmin(db);
            if (blocked is not null) return blocked;
            await audit.RecordAsync("delete", "user", id.ToString(), $"Deleted user {user.DisplayName} ({user.Email})");
            return Results.NoContent();
        }).RequireAny(Permissions.UsersDelete);

        // ---------- Roles ----------
        var roles = app.MapGroup("/api/roles");

        roles.MapGet("/", async (TorqdDb db) =>
            (await db.Roles.AsNoTracking().Include(r => r.Permissions).Include(r => r.Users).Include(r => r.TimeScopes)
                .OrderBy(r => r.Name).ToListAsync()).Select(RoleDto))
            .RequireAny(Permissions.RolesManage, Permissions.UsersManage, Permissions.UsersView);

        roles.MapGet("/{id:guid}", async (Guid id, TorqdDb db) =>
        {
            var r = await db.Roles.AsNoTracking().Include(x => x.Permissions).Include(x => x.Users).Include(x => x.TimeScopes).FirstOrDefaultAsync(x => x.Id == id);
            return r is null ? Results.NotFound() : Results.Ok(RoleDto(r));
        }).RequireAny(Permissions.RolesManage, Permissions.UsersManage, Permissions.UsersView);

        roles.MapPost("/", async (RoleSaveRequest req, TorqdDb db, AuditTrail audit) =>
        {
            var err = Validate.Required(req.Name, "Role name", 80) ?? BadPermissions(req.Permissions);
            if (err is not null) return Validate.Problem(err);
            var name = req.Name.Trim();
            if (await db.Roles.AnyAsync(r => r.Name == name)) return Validate.Problem("A role with that name already exists.", 409);
            var targets = await ValidTimeRoleIds(db, req.TimeManagedRoleIds);
            if (targets is null) return Validate.Problem("One of the chosen roles for time doesn't exist.");
            var role = new Role { Name = name, Description = Clean(req.Description) };
            role.Permissions = (req.Permissions ?? new()).Distinct().Select(p => new RolePermission { RoleId = role.Id, Permission = p }).ToList();
            role.TimeScopes = targets.Select(id => new RoleTimeScope { RoleId = role.Id, TargetRoleId = id }).ToList();
            db.Roles.Add(role);
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "role", role.Id.ToString(), $"Added role {role.Name}");
            return Results.Created($"/api/roles/{role.Id}", new { id = role.Id });
        }).RequireAny(Permissions.RolesManage);

        roles.MapPost("/{id:guid}/copy", async (Guid id, RoleCopyRequest req, TorqdDb db, AuditTrail audit) =>
        {
            var source = await db.Roles.AsNoTracking().Include(r => r.Permissions).Include(r => r.TimeScopes).FirstOrDefaultAsync(r => r.Id == id);
            if (source is null) return Results.NotFound();
            var err = Validate.Required(req.Name, "Role name", 80);
            if (err is not null) return Validate.Problem(err);
            var name = req.Name.Trim();
            if (await db.Roles.AnyAsync(r => r.Name == name)) return Validate.Problem("A role with that name already exists.", 409);
            var role = new Role { Name = name, Description = Clean(req.Description) };
            role.Permissions = source.Permissions.Select(p => new RolePermission { RoleId = role.Id, Permission = p.Permission }).ToList();
            role.TimeScopes = source.TimeScopes.Select(s => new RoleTimeScope { RoleId = role.Id, TargetRoleId = s.TargetRoleId }).ToList();
            db.Roles.Add(role);
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "role", role.Id.ToString(), $"Copied role {source.Name} as {role.Name}");
            return Results.Created($"/api/roles/{role.Id}", new { id = role.Id });
        }).RequireAny(Permissions.RolesManage);

        roles.MapPut("/{id:guid}", async (Guid id, RoleSaveRequest req, TorqdDb db, AuditTrail audit) =>
        {
            var role = await db.Roles.Include(r => r.Permissions).Include(r => r.TimeScopes).FirstOrDefaultAsync(r => r.Id == id);
            if (role is null) return Results.NotFound();
            var err = Validate.Required(req.Name, "Role name", 80) ?? BadPermissions(req.Permissions);
            if (err is not null) return Validate.Problem(err);
            var name = req.Name.Trim();
            if (await db.Roles.AnyAsync(r => r.Name == name && r.Id != id)) return Validate.Problem("A role with that name already exists.", 409);
            role.Name = name;
            role.Description = Clean(req.Description);
            role.UpdatedAt = DateTime.UtcNow;
            var wanted = (req.Permissions ?? new()).ToHashSet();
            // The Roles screen no longer sends standard or NetSuite keys. Keep those stored rows so a save cannot wipe them.
            foreach (var stored in role.Permissions)
                if (Permissions.HiddenFromCatalog.Contains(stored.Permission)) wanted.Add(stored.Permission);
            db.RolePermissions.RemoveRange(role.Permissions.Where(p => !wanted.Contains(p.Permission)));
            foreach (var p in wanted.Where(p => role.Permissions.All(x => x.Permission != p)))
                db.RolePermissions.Add(new RolePermission { RoleId = role.Id, Permission = p });
            if (req.TimeManagedRoleIds is not null)
            {
                var targets = await ValidTimeRoleIds(db, req.TimeManagedRoleIds);
                if (targets is null) return Validate.Problem("One of the chosen roles for time doesn't exist.");
                var set = targets.ToHashSet();
                db.RoleTimeScopes.RemoveRange(role.TimeScopes.Where(s => !set.Contains(s.TargetRoleId)));
                foreach (var tid in set.Where(tid => role.TimeScopes.All(s => s.TargetRoleId != tid)))
                    db.RoleTimeScopes.Add(new RoleTimeScope { RoleId = role.Id, TargetRoleId = tid });
            }
            var blocked = await SaveKeepingAnAdmin(db);
            if (blocked is not null) return blocked;
            await audit.RecordAsync("edit", "role", role.Id.ToString(), $"Edited role {role.Name}");
            return Results.Ok(new { id = role.Id });
        }).RequireAny(Permissions.RolesManage);

        roles.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var role = await db.Roles.FirstOrDefaultAsync(r => r.Id == id);
            if (role is null) return Results.NotFound();
            db.RoleTimeScopes.RemoveRange(db.RoleTimeScopes.Where(s => s.RoleId == id || s.TargetRoleId == id));
            db.Roles.Remove(role);
            var blocked = await SaveKeepingAnAdmin(db);
            if (blocked is not null) return blocked;
            await audit.RecordAsync("delete", "role", id.ToString(), $"Deleted role {role.Name}");
            return Results.NoContent();
        }).RequireAny(Permissions.RolesManage);
    }

    /// <summary>Saves, but refuses any change that would leave nobody able to manage roles.</summary>
    private static async Task<IResult?> SaveKeepingAnAdmin(TorqdDb db)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.SaveChangesAsync();
        var stillManaged = await db.Users.Where(u => u.IsActive)
            .AnyAsync(u => u.Roles.Any(ur => db.RolePermissions.Any(rp => rp.RoleId == ur.RoleId && rp.Permission == Permissions.RolesManage)));
        if (!stillManaged)
        {
            await tx.RollbackAsync();
            db.ChangeTracker.Clear();
            return Validate.Problem("This would leave nobody able to manage roles. Give another active user that permission first.", 409);
        }
        await tx.CommitAsync();
        return null;
    }

    internal static async Task<List<Guid>?> ValidRoleIds(TorqdDb db, List<Guid>? ids)
    {
        var wanted = (ids ?? new()).Distinct().ToList();
        if (wanted.Count == 0) return wanted;
        var found = await db.Roles.Where(r => wanted.Contains(r.Id)).Select(r => r.Id).ToListAsync();
        return found.Count == wanted.Count ? wanted : null;
    }

    static Task<List<Guid>?> ValidTimeRoleIds(TorqdDb db, List<Guid>? ids) => ValidRoleIds(db, ids ?? new());

    private static string? BadPermissions(List<string>? perms) =>
        (perms ?? new()).Any(p => !Permissions.Keys.Contains(p)) ? "One of the chosen permissions doesn't exist." : null;

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static object UserDto(User u, string? siteName = null) => new
    {
        u.Id, u.DisplayName, u.Email, u.IsActive, u.MustChangePassword, u.CreatedAt, u.UpdatedAt, u.SiteId, siteName,
        passwordChangeExempt = PasswordChange.IsExempt(u.Email),
        roles = u.Roles.Where(r => r.Role != null).Select(r => new { r.Role!.Id, r.Role.Name }).OrderBy(r => r.Name),
    };

    private static object RoleDto(Role r) => new
    {
        r.Id, r.Name, r.Description, r.CreatedAt, r.UpdatedAt,
        permissions = r.Permissions.Select(p => p.Permission).OrderBy(p => p),
        timeManagedRoleIds = r.TimeScopes.Select(s => s.TargetRoleId).OrderBy(id => id),
        userCount = r.Users.Count,
    };
}
