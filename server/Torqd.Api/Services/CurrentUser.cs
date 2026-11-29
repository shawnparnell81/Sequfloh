using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;

namespace Torqd.Api.Services;

/// <summary>Loads the signed-in user and the permissions their roles grant, once per request.</summary>
public class CurrentUser(IHttpContextAccessor http, TorqdDb db)
{
    private bool _loaded;
    private Domain.User? _user;
    private HashSet<string> _permissions = new();

    public async Task<Domain.User?> GetAsync()
    {
        await LoadAsync();
        return _user;
    }

    public async Task<HashSet<string>> PermissionsAsync()
    {
        await LoadAsync();
        return _permissions;
    }

    public async Task<bool> HasAsync(string permission) => (await PermissionsAsync()).Contains(permission);

    private async Task LoadAsync()
    {
        if (_loaded) return;
        _loaded = true;
        var idText = http.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(idText, out var id)) return;
        _user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id && u.IsActive);
        if (_user is null) return;
        var perms = await db.UserRoles.Where(ur => ur.UserId == id)
            .Join(db.RolePermissions, ur => ur.RoleId, rp => rp.RoleId, (ur, rp) => rp.Permission)
            .Distinct().ToListAsync();
        _permissions = perms.ToHashSet();
    }
}
