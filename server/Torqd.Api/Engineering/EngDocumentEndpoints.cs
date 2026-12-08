using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Files;
using Torqd.Api.Services;

namespace Torqd.Api.Engineering;

public record EngDocPointers(Guid? ProceduresFolderId, Guid? CalibrationFileId, Guid? MasterDocumentsFileId);
public record ApprovalToggles(Dictionary<string, bool> Areas);
public record ApprovalRequest(string Area, string SubjectType, Guid SubjectId, int Version);

public static class EngDocumentEndpoints
{
    public static void MapEngDocuments(this RouteGroupBuilder g)
    {
        g.MapGet("/docs/procedures", async (Guid? folderId, TorqdDb db, DocumentApproval docs) =>
        {
            await docs.EnsureDefaultsAsync();
            var rootId = await docs.GetGuidSettingAsync(EngDocSettings.ProceduresFolderKey);
            if (rootId is null) return Results.Ok(new { folder = (object?)null, files = Array.Empty<object>(), folders = Array.Empty<object>(), crumbs = Array.Empty<object>(), path = (string?)null, rootId = (Guid?)null });
            var root = await db.Folders.AsNoTracking().FirstOrDefaultAsync(f => f.Id == rootId);
            if (root is null) return Results.Ok(new { folder = (object?)null, files = Array.Empty<object>(), folders = Array.Empty<object>(), crumbs = Array.Empty<object>(), path = (string?)null, rootId = (Guid?)null });
            var folder = root;
            if (folderId is { } asked && asked != root.Id)
            {
                var chosen = await db.Folders.AsNoTracking().FirstOrDefaultAsync(f => f.Id == asked);
                if (chosen is null || !await IsUnderAsync(db, root.Id, chosen)) return Validate.Problem("That folder isn't inside the Procedures folder.");
                folder = chosen;
            }
            var trail = await FolderPathAsync(db, folder);
            var crumbs = await CrumbsFromAsync(db, root.Id, folder);
            var list = await db.Files.AsNoTracking().Where(f => f.FolderId == folder.Id && f.Scope == FileScope.Files && f.ArchivedAt == null).OrderBy(f => f.NameKey).ToListAsync();
            var required = await docs.RequiredAsync("policies-procedures");
            var files = new List<object>();
            foreach (var f in list)
            {
                var row = FileEndpoints.FileDto(f);
                if (required) files.Add(new { file = row, approval = await docs.StatusForFileAsync(f) });
                else files.Add(new { file = row });
            }
            var folders = await ChildFoldersAsync(db, folder.Id, lstOnly: false);
            return Results.Ok(new { folder = new { folder.Id, folder.Name }, rootId = root.Id, path = trail, crumbs, folders, files });
        }).RequireAny(Permissions.EngView);

        g.MapGet("/docs/calibration", (TorqdDb db, DocumentApproval docs, FileService files) => FileTabAsync(db, docs, files, EngDocSettings.CalibrationFileKey)).RequireAny(Permissions.EngView);
        g.MapGet("/docs/master-documents", async (Guid? fileId, TorqdDb db, DocumentApproval docs, FileService files) =>
        {
            if (fileId is null) return await FileTabAsync(db, docs, files, EngDocSettings.MasterDocumentsFileKey);
            return await MasterListFileAsync(db, docs, files, fileId.Value);
        }).RequireAny(Permissions.EngView);

        // LST- files under the quality manual folder, in the same folders they have in the File Room. Other files in that folder stay in Files.
        g.MapGet("/docs/master-lists", async (Guid? folderId, TorqdDb db, DocumentApproval docs) =>
        {
            await docs.EnsureDefaultsAsync();
            var rootId = await docs.FindFolderAsync(EngDocSettings.QualityManualPath);
            if (rootId is null) return Results.Ok(new { folder = (object?)null, path = (string?)null, rootId = (Guid?)null, crumbs = Array.Empty<object>(), folders = Array.Empty<object>(), files = Array.Empty<object>() });
            var root = await db.Folders.AsNoTracking().FirstAsync(f => f.Id == rootId);
            var folder = root;
            if (folderId is { } asked && asked != root.Id)
            {
                var chosen = await db.Folders.AsNoTracking().FirstOrDefaultAsync(f => f.Id == asked);
                if (chosen is null || !await IsUnderAsync(db, root.Id, chosen)) return Validate.Problem("That folder isn't inside the quality manual folder.");
                folder = chosen;
            }
            var files = await db.Files.AsNoTracking()
                .Where(f => f.FolderId == folder.Id && f.Scope == FileScope.Files && f.ArchivedAt == null && f.NameKey.StartsWith("lst-"))
                .OrderBy(f => f.NameKey)
                .Select(f => new { f.Id, f.Name, f.Size, f.UpdatedAt }).ToListAsync();
            return Results.Ok(new
            {
                folder = new { folder.Id, folder.Name },
                rootId = root.Id,
                path = await FolderPathAsync(db, folder),
                crumbs = await CrumbsFromAsync(db, root.Id, folder),
                folders = await ChildFoldersAsync(db, folder.Id, lstOnly: true),
                files,
            });
        }).RequireAny(Permissions.EngView);

        g.MapGet("/docs/approval/flags", async (DocumentApproval docs) => Results.Ok(new { areas = await docs.FlagsAsync() })).RequireAny(Permissions.EngView, Permissions.SettingsManage);

        g.MapGet("/docs/approval/file/{id:guid}", async (Guid id, TorqdDb db, DocumentApproval docs) =>
        {
            var f = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (f is null) return Results.NotFound();
            return Results.Ok(await docs.StatusForFileAsync(f));
        }).RequireAny(Permissions.EngView, Permissions.FilesView);

        g.MapPost("/docs/approval/file/{id:guid}/approve", async (Guid id, TorqdDb db, DocumentApproval docs, CurrentUser current) =>
        {
            var f = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (f is null) return Results.NotFound();
            var me = await current.GetAsync();
            var (ok, err) = await docs.ApproveFileAsync(f, new Actor(me?.Id, me?.DisplayName));
            return ok ? Results.Ok(await docs.StatusForFileAsync(f)) : Validate.Problem(err ?? "Couldn't approve.");
        }).RequireAny(Permissions.DocsApprove);

        g.MapGet("/docs/approval/subject", async (string area, string subjectType, Guid subjectId, int version, DocumentApproval docs) =>
            Results.Ok(await docs.StatusForSubjectAsync(area, subjectType, subjectId, version)))
            .RequireAny(Permissions.EngView);

        g.MapPost("/docs/approval/approve", async (ApprovalRequest req, DocumentApproval docs, CurrentUser current) =>
        {
            if (!ApprovalAreas.Known(req.Area)) return Validate.Problem("Unknown approval area.");
            var me = await current.GetAsync();
            var (ok, err) = await docs.ApproveSubjectAsync(req.Area, req.SubjectType, req.SubjectId, req.Version, req.SubjectType, new Actor(me?.Id, me?.DisplayName));
            return ok ? Results.Ok(await docs.StatusForSubjectAsync(req.Area, req.SubjectType, req.SubjectId, req.Version)) : Validate.Problem(err ?? "Couldn't approve.");
        }).RequireAny(Permissions.DocsApprove);
    }

    public static void MapEngDocumentSettings(this WebApplication app)
    {
        app.MapGet("/api/admin/document-settings", async (TorqdDb db, DocumentApproval docs, FileService files) =>
        {
            await docs.EnsureDefaultsAsync();
            var procId = await docs.GetGuidSettingAsync(EngDocSettings.ProceduresFolderKey);
            var calId = await docs.GetGuidSettingAsync(EngDocSettings.CalibrationFileKey);
            var masterId = await docs.GetGuidSettingAsync(EngDocSettings.MasterDocumentsFileKey);
            return Results.Ok(new
            {
                proceduresFolder = await FolderRef(db, files, procId),
                calibrationFile = await FileRef(db, files, calId),
                masterDocumentsFile = await FileRef(db, files, masterId),
                approval = await docs.FlagsAsync(),
            });
        }).RequireAny(Permissions.SettingsManage);

        app.MapPut("/api/admin/document-settings/pointers", async (EngDocPointers req, TorqdDb db, DocumentApproval docs, AuditTrail audit) =>
        {
            if (req.ProceduresFolderId is { } pf && !await db.Folders.AnyAsync(f => f.Id == pf)) return Validate.Problem("That Procedures folder isn't in the File Room.");
            if (req.CalibrationFileId is { } cf && !await db.Files.AnyAsync(f => f.Id == cf && f.Scope == FileScope.Files)) return Validate.Problem("That Calibration file isn't in the File Room.");
            if (req.MasterDocumentsFileId is { } mf && !await db.Files.AnyAsync(f => f.Id == mf && f.Scope == FileScope.Files)) return Validate.Problem("That Master Documents file isn't in the File Room.");
            await docs.SetGuidSettingAsync(EngDocSettings.ProceduresFolderKey, req.ProceduresFolderId);
            await docs.SetGuidSettingAsync(EngDocSettings.CalibrationFileKey, req.CalibrationFileId);
            await docs.SetGuidSettingAsync(EngDocSettings.MasterDocumentsFileKey, req.MasterDocumentsFileId);
            await audit.RecordAsync("setting", "eng-docs", "pointers", "Changed the Engineering document folder and file targets");
            return Results.Ok();
        }).RequireAny(Permissions.SettingsManage);

        app.MapPut("/api/admin/document-settings/approval", async (ApprovalToggles req, DocumentApproval docs, AuditTrail audit) =>
        {
            foreach (var (key, on) in req.Areas ?? [])
            {
                if (!ApprovalAreas.Known(key)) return Validate.Problem($"Unknown approval area '{key}'.");
                await docs.SetRequiredAsync(key, on);
            }
            await audit.RecordAsync("setting", "approval", "areas", "Changed which document areas require approval");
            return Results.Ok(new { areas = await docs.FlagsAsync() });
        }).RequireAny(Permissions.SettingsManage);
    }

    static async Task<IResult> FileTabAsync(TorqdDb db, DocumentApproval docs, FileService files, string settingKey)
    {
        await docs.EnsureDefaultsAsync();
        var id = await docs.GetGuidSettingAsync(settingKey);
        if (id is null) return Results.Ok(new { file = (object?)null, path = (string?)null, versions = Array.Empty<object>() });
        var f = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Scope == FileScope.Files && x.ArchivedAt == null);
        if (f is null) return Results.Ok(new { file = (object?)null, path = (string?)null, versions = Array.Empty<object>() });
        var versions = await db.FileVersions.AsNoTracking().Where(v => v.FileId == f.Id).OrderByDescending(v => v.Number)
            .Select(v => new { v.Number, v.Size, v.UploadedAt, v.UploadedByName, v.Note }).ToListAsync();
        var trail = await files.BreadcrumbAsync(f.FolderId);
        return Results.Ok(new { file = FileEndpoints.FileDto(f), path = string.Join(" / ", trail.Select(t => t.Name)), versions });
    }

    static async Task<IResult> MasterListFileAsync(TorqdDb db, DocumentApproval docs, FileService files, Guid fileId)
    {
        await docs.EnsureDefaultsAsync();
        var rootId = await docs.FindFolderAsync(EngDocSettings.QualityManualPath);
        var f = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == fileId && x.Scope == FileScope.Files && x.ArchivedAt == null);
        if (rootId is null || f is null || !f.NameKey.StartsWith("lst-")) return Results.NotFound();
        var home = f.FolderId is { } fid ? await db.Folders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == fid) : null;
        if (home is null || !await IsUnderAsync(db, rootId.Value, home)) return Results.NotFound();
        var versions = await db.FileVersions.AsNoTracking().Where(v => v.FileId == f.Id).OrderByDescending(v => v.Number)
            .Select(v => new { v.Number, v.Size, v.UploadedAt, v.UploadedByName, v.Note }).ToListAsync();
        var trail = await files.BreadcrumbAsync(f.FolderId);
        return Results.Ok(new { file = FileEndpoints.FileDto(f), path = string.Join(" / ", trail.Select(t => t.Name)), versions });
    }

    static async Task<bool> IsUnderAsync(TorqdDb db, Guid rootId, Folder folder)
    {
        var guard = 0;
        Guid? id = folder.Id;
        while (id is Guid cur && guard++ < 200)
        {
            if (cur == rootId) return true;
            id = await db.Folders.AsNoTracking().Where(f => f.Id == cur).Select(f => f.ParentId).FirstOrDefaultAsync();
        }
        return false;
    }

    static async Task<List<object>> CrumbsFromAsync(TorqdDb db, Guid rootId, Folder folder)
    {
        var crumbs = new List<object>();
        var guard = 0;
        var cur = folder;
        var stack = new List<Folder>();
        while (guard++ < 200)
        {
            stack.Insert(0, cur);
            if (cur.Id == rootId || cur.ParentId is null) break;
            var parent = await db.Folders.AsNoTracking().FirstOrDefaultAsync(f => f.Id == cur.ParentId);
            if (parent is null) break;
            cur = parent;
        }
        foreach (var c in stack) crumbs.Add(new { c.Id, c.Name });
        return crumbs;
    }

    static async Task<List<object>> ChildFoldersAsync(TorqdDb db, Guid parentId, bool lstOnly)
    {
        var kids = await db.Folders.AsNoTracking().Where(f => f.ParentId == parentId).OrderBy(f => f.NameKey).Select(f => new { f.Id, f.Name }).ToListAsync();
        var ids = kids.Select(k => k.Id).ToList();
        var files = await db.Files.AsNoTracking()
            .Where(f => f.FolderId != null && ids.Contains(f.FolderId.Value) && f.Scope == FileScope.Files && f.ArchivedAt == null)
            .Select(f => new { f.FolderId, f.NameKey }).ToListAsync();
        return kids.Select(k => (object)new
        {
            k.Id,
            k.Name,
            files = files.Count(f => f.FolderId == k.Id && (!lstOnly || f.NameKey.StartsWith("lst-"))),
        }).ToList();
    }

    static async Task<string> FolderPathAsync(TorqdDb db, Folder folder)
    {
        var names = new List<string> { folder.Name };
        var parent = folder.ParentId;
        var guard = 0;
        while (parent is { } pid && guard++ < 200)
        {
            var p = await db.Folders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == pid);
            if (p is null) break;
            names.Insert(0, p.Name);
            parent = p.ParentId;
        }
        return string.Join(" / ", names);
    }

    static async Task<object?> FolderRef(TorqdDb db, FileService files, Guid? id)
    {
        if (id is null) return null;
        var f = await db.Folders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (f is null) return null;
        var trail = await files.BreadcrumbAsync(f.Id);
        return new { f.Id, f.Name, path = string.Join(" / ", trail.Select(t => t.Name)) };
    }

    static async Task<object?> FileRef(TorqdDb db, FileService files, Guid? id)
    {
        if (id is null) return null;
        var f = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Scope == FileScope.Files);
        if (f is null) return null;
        var trail = await files.BreadcrumbAsync(f.FolderId);
        return new { f.Id, f.Name, path = string.Join(" / ", trail.Select(t => t.Name).Append(f.Name)) };
    }
}
