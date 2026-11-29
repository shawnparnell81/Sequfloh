using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;

namespace Torqd.Api.Services;

/// <summary>
/// Records real changes (create, edit, delete) only while an Admin has the audit trail
/// turned on. It is off until someone with the audit permission turns it on.
/// </summary>
public class AuditTrail(TorqdDb db, CurrentUser current)
{
    public const string SettingKey = "audit.enabled";

    public async Task<bool> IsEnabledAsync()
    {
        var s = await db.Settings.AsNoTracking().FirstOrDefaultAsync(x => x.Key == SettingKey);
        return s?.Value == "true";
    }

    public async Task RecordAsync(string action, string entityType, string entityId, string summary, bool force = false)
    {
        if (!force && !await IsEnabledAsync()) return;
        var user = await current.GetAsync();
        db.AuditEntries.Add(new AuditEntry
        {
            UserId = user?.Id,
            UserName = user?.DisplayName,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Summary = summary.Length > 600 ? summary[..600] : summary,
        });
        await db.SaveChangesAsync();
    }
}
