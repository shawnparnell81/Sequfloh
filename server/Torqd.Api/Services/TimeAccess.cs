using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;

namespace Torqd.Api.Services;

/// <summary>Who the signed-in person can see and manage time for: themselves always, everyone with Manage everyone's time, or people whose roles their role lists.</summary>
public sealed class TimeAccess
{
    public Guid MeId { get; }
    /// <summary>The person has Manage everyone's time, so every person's time is in scope.</summary>
    public bool All { get; }
    /// <summary>They can see a team timesheet: either everyone, or at least one role is listed on their role.</summary>
    public bool CanManageTeam { get; }
    /// <summary>People whose roles are listed on the signed-in person's roles. Does not automatically include the signed-in person.</summary>
    public List<Guid> ManagedUserIds { get; }

    TimeAccess(Guid meId, bool all, bool canManageTeam, List<Guid> managedUserIds)
    {
        MeId = meId;
        All = all;
        CanManageTeam = canManageTeam;
        ManagedUserIds = managedUserIds;
    }

    public bool CanSee(Guid userId) => userId == MeId || All || ManagedUserIds.Contains(userId);

    /// <summary>Edit, delete, add for someone else, or approve or reject a correction. Own finished time still goes through a correction request unless the person has Manage everyone's time or their own role is listed.</summary>
    public bool CanManage(Guid userId) => All || ManagedUserIds.Contains(userId);

    public IQueryable<TimeEntry> Entries(IQueryable<TimeEntry> q, Guid? userId)
    {
        if (userId is { } u) return CanSee(u) ? q.Where(t => t.UserId == u) : q.Where(t => false);
        if (All) return q;
        var me = MeId;
        var ids = ManagedUserIds;
        return q.Where(t => t.UserId == me || ids.Contains(t.UserId));
    }

    public HashSet<Guid>? VisibleUserIdsOrNull()
    {
        if (All) return null;
        var set = new HashSet<Guid>(ManagedUserIds) { MeId };
        return set;
    }

    public static async Task<TimeAccess> ForAsync(TorqdDb db, CurrentUser current)
    {
        var me = (await current.GetAsync())!;
        if (await current.HasAsync(Permissions.TimeManage))
            return new TimeAccess(me.Id, true, true, []);

        var myRoleIds = await db.UserRoles.AsNoTracking().Where(ur => ur.UserId == me.Id).Select(ur => ur.RoleId).ToListAsync();
        var targetRoleIds = await db.RoleTimeScopes.AsNoTracking().Where(s => myRoleIds.Contains(s.RoleId)).Select(s => s.TargetRoleId).Distinct().ToListAsync();
        if (targetRoleIds.Count == 0)
            return new TimeAccess(me.Id, false, false, []);

        var users = await db.UserRoles.AsNoTracking().Where(ur => targetRoleIds.Contains(ur.RoleId)).Select(ur => ur.UserId).Distinct().ToListAsync();
        return new TimeAccess(me.Id, false, true, users);
    }
}
