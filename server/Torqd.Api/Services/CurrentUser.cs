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

    /// <summary>The signed-in user if this request has already loaded them; never queries. Used when the change history is written during a save.</summary>
    public Domain.User? LoadedUser => _loaded ? _user : null;

    /// <summary>The name in the sign-in cookie, for requests where the user hasn't been loaded.</summary>
    public (Guid? Id, string? Name) CookieIdentity()
    {
        var u = http.HttpContext?.User;
        return Guid.TryParse(u?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? (id, u!.FindFirstValue(ClaimTypes.Name)) : (null, null);
    }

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
        // erp.view was added after the first-run Admin role was saved, so that role does not hold it.
        // Someone who can already open Admin settings can open NetSuite too. Stored role rows are left as they are.
        if (_permissions.Contains(Domain.Permissions.SettingsManage) || _permissions.Contains(Domain.Permissions.RolesManage))
        {
            _permissions.Add(Domain.Permissions.ErpView);
            _permissions.Add(Domain.Permissions.ErpManage);
        }
    }
}
