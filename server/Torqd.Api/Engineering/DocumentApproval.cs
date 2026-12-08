using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Files;
using Torqd.Api.Services;

namespace Torqd.Api.Engineering;

/// <summary>An area that can require approval of a saved edit. New areas are added to Areas; all stay off until an Admin turns one on.</summary>
public record ApprovalArea(string Key, string Label);

public static class ApprovalAreas
{
    public static readonly ApprovalArea[] All =
    [
        new("policies-procedures", "Policies and Procedures"),
        new("drawings", "Drawings"),
        new("work-instructions", "Work Instructions"),
    ];

    public static string SettingKey(string area) => $"approval.{area}";
    public static bool Known(string key) => All.Any(a => a.Key == key);
}

/// <summary>A saved edit waiting for, or given, approval in an area that requires it. Nothing is written while that area is off.</summary>
public class DocumentEditApproval
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Area { get; set; } = "";
    public string SubjectType { get; set; } = "file";
    public Guid SubjectId { get; set; }
    public int Version { get; set; }
    public string Status { get; set; } = Pending;
    public DateTime SavedAt { get; set; } = DateTime.UtcNow;
    public string? SavedByName { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? ApprovedByName { get; set; }
    public Guid? ApprovedByUserId { get; set; }

    public const string Pending = "pending";
    public const string Approved = "approved";
}

/// <summary>Where the Engineering Procedures, Calibration and Master Documents tabs look. IDs live in settings, never in code; missing ones are filled once from these exact File Room names.</summary>
public static class EngDocSettings
{
    public const string ProceduresFolderKey = "eng.docs.proceduresFolderId";
    public const string CalibrationFileKey = "eng.docs.calibrationFileId";
    public const string MasterDocumentsFileKey = "eng.docs.masterDocumentsFileId";
    public static readonly string[] ProceduresPath = ["ISO Compliance documents", "02_Procedures", "Procedures"];
    public static readonly string[] QualityManualPath = ["ISO Compliance documents", "01_Quality_Manual"];
    public const string CalibrationName = "LST-EQP-001 - Master Equipment List - Rev B.xlsx";
    public const string MasterDocumentsName = "LST-GEN-001 - Master Document List - Rev B.xlsx";
}

public class DocumentApproval(TorqdDb db, AuditTrail audit)
{
    public async Task<IReadOnlyList<object>> FlagsAsync()
    {
        var keys = ApprovalAreas.All.Select(a => ApprovalAreas.SettingKey(a.Key)).ToList();
        var on = await db.Settings.AsNoTracking().Where(s => keys.Contains(s.Key) && s.Value == "true").Select(s => s.Key).ToListAsync();
        return ApprovalAreas.All.Select(a => (object)new { a.Key, a.Label, required = on.Contains(ApprovalAreas.SettingKey(a.Key)) }).ToList();
    }

    public async Task<bool> RequiredAsync(string area)
    {
        if (!ApprovalAreas.Known(area)) return false;
        var v = await db.Settings.AsNoTracking().Where(s => s.Key == ApprovalAreas.SettingKey(area)).Select(s => s.Value).FirstOrDefaultAsync();
        return v == "true";
    }

    public async Task SetRequiredAsync(string area, bool required)
    {
        if (!ApprovalAreas.Known(area)) return;
        var key = ApprovalAreas.SettingKey(area);
        var s = await db.Settings.FirstOrDefaultAsync(x => x.Key == key);
        var value = required ? "true" : "false";
        if (s is null) db.Settings.Add(new AppSetting { Key = key, Value = value });
        else s.Value = value;
        await db.SaveChangesAsync();
    }

    /// <summary>When an area is on and this file belongs to it, record a pending approval for the new version. Off: does nothing.</summary>
    public async Task NoteSavedAsync(StoredFile file, Actor actor, CancellationToken ct = default)
    {
        var area = await AreaForFileAsync(file, ct);
        if (area is null || !await RequiredAsync(area)) return;
        var version = file.CurrentVersion;
        if (await db.DocumentEditApprovals.AnyAsync(x => x.SubjectType == "file" && x.SubjectId == file.Id && x.Version == version, ct)) return;
        db.DocumentEditApprovals.Add(new DocumentEditApproval
        {
            Area = area, SubjectType = "file", SubjectId = file.Id, Version = version,
            Status = DocumentEditApproval.Pending, SavedAt = DateTime.UtcNow, SavedByName = actor.Name,
        });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The master files (the Master Documents and Master Equipment List tabs' files) are edited directly: no check-out, and saving never changes the version.</summary>
    public async Task<bool> IsMasterFileAsync(StoredFile file, CancellationToken ct = default)
    {
        if (file.Scope != FileScope.Files) return false;
        await EnsureDefaultsAsync();
        var keys = new[] { EngDocSettings.MasterDocumentsFileKey, EngDocSettings.CalibrationFileKey };
        var ids = await db.Settings.AsNoTracking().Where(s => keys.Contains(s.Key)).Select(s => s.Value).ToListAsync(ct);
        return ids.Contains(file.Id.ToString());
    }

    /// <summary>Master files and files in the Procedures folder are edited directly: no check-out, and saving never changes the version.</summary>
    public async Task<bool> SavesInPlaceAsync(StoredFile file, CancellationToken ct = default) =>
        await IsMasterFileAsync(file, ct) || await AreaForFileAsync(file, ct) == "policies-procedures";

    public async Task<string?> AreaForFileAsync(StoredFile file, CancellationToken ct = default)
    {
        await EnsureDefaultsAsync();
        var proc = await GetGuidSettingAsync(EngDocSettings.ProceduresFolderKey);
        if (proc is { } folderId && file.Scope == FileScope.Files && file.FolderId is { } fid && await UnderFolderAsync(folderId, fid, ct))
            return "policies-procedures";
        return null;
    }

    /// <summary>True when folderId is the procedures folder or a folder inside it.</summary>
    private async Task<bool> UnderFolderAsync(Guid rootId, Guid folderId, CancellationToken ct)
    {
        var guard = 0;
        Guid? id = folderId;
        while (id is Guid cur && guard++ < 200)
        {
            if (cur == rootId) return true;
            id = await db.Folders.AsNoTracking().Where(f => f.Id == cur).Select(f => f.ParentId).FirstOrDefaultAsync(ct);
        }
        return false;
    }

    /// <summary>When an area is on, record a pending approval for this subject and version. Off: does nothing. Does not change any revision field.</summary>
    public async Task NoteSubjectSavedAsync(string area, string subjectType, Guid subjectId, int version, Actor actor, CancellationToken ct = default)
    {
        if (!ApprovalAreas.Known(area) || !await RequiredAsync(area)) return;
        if (await db.DocumentEditApprovals.AnyAsync(x => x.Area == area && x.SubjectType == subjectType && x.SubjectId == subjectId && x.Version == version, ct)) return;
        db.DocumentEditApprovals.Add(new DocumentEditApproval
        {
            Area = area, SubjectType = subjectType, SubjectId = subjectId, Version = version,
            Status = DocumentEditApproval.Pending, SavedAt = DateTime.UtcNow, SavedByName = actor.Name,
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task<object> StatusForSubjectAsync(string area, string subjectType, Guid subjectId, int version)
    {
        if (!await RequiredAsync(area)) return new { required = false };
        var row = await db.DocumentEditApprovals.AsNoTracking()
            .Where(x => x.Area == area && x.SubjectType == subjectType && x.SubjectId == subjectId && x.Version == version)
            .OrderByDescending(x => x.SavedAt).FirstOrDefaultAsync();
        return new
        {
            required = true, area, version,
            status = row?.Status,
            savedAt = row?.SavedAt, savedByName = row?.SavedByName,
            approvedAt = row?.ApprovedAt, approvedByName = row?.ApprovedByName,
        };
    }

    public async Task<(bool ok, string? error)> ApproveSubjectAsync(string area, string subjectType, Guid subjectId, int version, string name, Actor actor)
    {
        if (!ApprovalAreas.Known(area) || !await RequiredAsync(area)) return (false, "This doesn't need approval.");
        var row = await db.DocumentEditApprovals
            .Where(x => x.Area == area && x.SubjectType == subjectType && x.SubjectId == subjectId && x.Version == version)
            .OrderByDescending(x => x.SavedAt).FirstOrDefaultAsync();
        if (row is null)
        {
            row = new DocumentEditApproval
            {
                Area = area, SubjectType = subjectType, SubjectId = subjectId, Version = version,
                Status = DocumentEditApproval.Pending, SavedAt = DateTime.UtcNow,
            };
            db.DocumentEditApprovals.Add(row);
        }
        if (row.Status == DocumentEditApproval.Approved) return (true, null);
        row.Status = DocumentEditApproval.Approved;
        row.ApprovedAt = DateTime.UtcNow;
        row.ApprovedByName = actor.Name;
        row.ApprovedByUserId = actor.Id;
        await db.SaveChangesAsync();
        await audit.RecordAsync("approve", "document-edit", subjectId.ToString(), $"Approved a saved edit of {name} (version {version})");
        return (true, null);
    }

    public async Task<object> StatusForFileAsync(StoredFile file)
    {
        var area = await AreaForFileAsync(file);
        if (area is null || !await RequiredAsync(area)) return new { required = false };
        var row = await db.DocumentEditApprovals.AsNoTracking()
            .Where(x => x.SubjectType == "file" && x.SubjectId == file.Id && x.Version == file.CurrentVersion)
            .OrderByDescending(x => x.SavedAt).FirstOrDefaultAsync();
        return new
        {
            required = true, area, version = file.CurrentVersion,
            status = row?.Status,
            savedAt = row?.SavedAt, savedByName = row?.SavedByName,
            approvedAt = row?.ApprovedAt, approvedByName = row?.ApprovedByName,
        };
    }

    public async Task<(bool ok, string? error)> ApproveFileAsync(StoredFile file, Actor actor)
    {
        var area = await AreaForFileAsync(file);
        if (area is null || !await RequiredAsync(area)) return (false, "This file doesn't need approval.");
        var row = await db.DocumentEditApprovals
            .Where(x => x.SubjectType == "file" && x.SubjectId == file.Id && x.Version == file.CurrentVersion)
            .OrderByDescending(x => x.SavedAt).FirstOrDefaultAsync();
        if (row is null)
        {
            row = new DocumentEditApproval
            {
                Area = area, SubjectType = "file", SubjectId = file.Id, Version = file.CurrentVersion,
                Status = DocumentEditApproval.Pending, SavedAt = file.UpdatedAt, SavedByName = file.UpdatedByName,
            };
            db.DocumentEditApprovals.Add(row);
        }
        if (row.Status == DocumentEditApproval.Approved) return (true, null);
        row.Status = DocumentEditApproval.Approved;
        row.ApprovedAt = DateTime.UtcNow;
        row.ApprovedByName = actor.Name;
        row.ApprovedByUserId = actor.Id;
        await db.SaveChangesAsync();
        await audit.RecordAsync("approve", "document-edit", file.Id.ToString(), $"Approved a saved edit of {file.Name} (version {file.CurrentVersion})");
        return (true, null);
    }

    public async Task<Guid?> GetGuidSettingAsync(string key)
    {
        var v = await db.Settings.AsNoTracking().Where(s => s.Key == key).Select(s => s.Value).FirstOrDefaultAsync();
        return Guid.TryParse(v, out var id) ? id : null;
    }

    public async Task SetGuidSettingAsync(string key, Guid? id)
    {
        var s = await db.Settings.FirstOrDefaultAsync(x => x.Key == key);
        var value = id?.ToString() ?? "";
        if (s is null) db.Settings.Add(new AppSetting { Key = key, Value = value });
        else s.Value = value;
        await db.SaveChangesAsync();
    }

    public async Task EnsureDefaultsAsync()
    {
        if (await GetGuidSettingAsync(EngDocSettings.ProceduresFolderKey) is null
            && await FindFolderAsync(EngDocSettings.ProceduresPath) is { } proc)
            await SetGuidSettingAsync(EngDocSettings.ProceduresFolderKey, proc);
        var manual = await FindFolderAsync(EngDocSettings.QualityManualPath);
        if (manual is { } mid)
        {
            if (await GetGuidSettingAsync(EngDocSettings.CalibrationFileKey) is null
                && await FindFileAsync(mid, EngDocSettings.CalibrationName) is { } cal)
                await SetGuidSettingAsync(EngDocSettings.CalibrationFileKey, cal);
            if (await GetGuidSettingAsync(EngDocSettings.MasterDocumentsFileKey) is null
                && await FindFileAsync(mid, EngDocSettings.MasterDocumentsName) is { } docs)
                await SetGuidSettingAsync(EngDocSettings.MasterDocumentsFileKey, docs);
        }
    }

    public async Task<Guid?> FindFolderAsync(string[] path)
    {
        Guid? parent = null;
        foreach (var name in path)
        {
            var key = FileNames.Key(name);
            var f = await db.Folders.AsNoTracking().FirstOrDefaultAsync(x => x.ParentId == parent && x.NameKey == key);
            if (f is null) return null;
            parent = f.Id;
        }
        return parent;
    }

    public async Task<Guid?> FindFileAsync(Guid folderId, string name)
    {
        var key = FileNames.Key(name);
        return await db.Files.AsNoTracking()
            .Where(f => f.FolderId == folderId && f.Scope == FileScope.Files && f.ArchivedAt == null && f.NameKey == key)
            .Select(f => (Guid?)f.Id).FirstOrDefaultAsync();
    }
}
