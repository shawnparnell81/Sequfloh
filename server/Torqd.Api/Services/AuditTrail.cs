using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;

namespace Torqd.Api.Services;

/// <summary>
/// The change history. It is always on and cannot be turned off: every create, edit, delete and cancel is recorded
/// with who did it, when, which record, and what changed. The field by field detail is written automatically by
/// <see cref="AuditInterceptor"/> whenever the database saves; <see cref="RecordAsync"/> adds the plain-English line
/// for an action (and replaces the automatic line for the same record in the same request, so a change is listed once).
/// </summary>
public class AuditTrail(TorqdDb db, CurrentUser current, AuditScope scope)
{
    /// <summary>Kept so older callers compile. The history is always on.</summary>
    public const string SettingKey = "audit.enabled";

    public Task<bool> IsEnabledAsync() => Task.FromResult(true);

    /// <summary>For saves that arrive without a signed-in cookie (the document editor's save callback): record the person the editor names.</summary>
    public void ActAs(Guid? userId, string? name) => scope.ActAs(userId, name);

    public async Task RecordAsync(string action, string entityType, string entityId, string summary, bool force = false)
    {
        var text = summary.Length > 600 ? summary[..600] : summary;
        if (scope.TryMerge(entityType, entityId, out var existing))
        {
            existing.Action = action;
            existing.Summary = text;
            await db.SaveChangesAsync();
            return;
        }
        var user = await current.GetAsync();
        var who = scope.Actor(user);
        db.AuditEntries.Add(new AuditEntry
        {
            UserId = who.Id,
            UserName = who.Name,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Summary = text,
        });
        await db.SaveChangesAsync();
    }
}

/// <summary>Per request: who is acting when the cookie can't say, and the automatic lines this request wrote (so the action line can replace them).</summary>
public class AuditScope
{
    private Guid? _id;
    private string? _name;
    private bool _actAs;
    private readonly List<AuditEntry> _auto = new();
    private readonly HashSet<long> _merged = new();

    public void ActAs(Guid? id, string? name) { _id = id; _name = name; _actAs = true; }

    public (Guid? Id, string? Name) Actor(User? user)
    {
        if (_actAs) return (_id, string.Equals(_name, "Admin", StringComparison.OrdinalIgnoreCase) ? "Administrator" : _name);
        if (user is null) return (null, null);
        return (user.Id, NameFor(user.Email, user.DisplayName));
    }

    /// <summary>The Admin account always shows as Administrator.</summary>
    public static string NameFor(string? email, string? displayName) =>
        string.Equals(email, "admin@torqd.com", StringComparison.OrdinalIgnoreCase) ? "Administrator" : displayName ?? "";

    public void AddAuto(AuditEntry e) { lock (_auto) _auto.Add(e); }

    public bool TryMerge(string type, string id, out AuditEntry entry)
    {
        lock (_auto)
        {
            entry = _auto.LastOrDefault(a => a.EntityType == type && a.EntityId == id && !_merged.Contains(a.Id))!;
            if (entry is null) return false;
            _merged.Add(entry.Id);
            return true;
        }
    }

    /// <summary>The only way an existing history row may be touched: a line written earlier in this same request, rewritten to its plain-English wording.</summary>
    public bool MayRewrite(long id) { lock (_auto) return _auto.Any(a => a.Id == id); }
}
