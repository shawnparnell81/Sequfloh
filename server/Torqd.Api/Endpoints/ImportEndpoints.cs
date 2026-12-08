using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Engineering;
using Torqd.Api.Files;
using Torqd.Api.Forms;
using Torqd.Api.Services;

namespace Torqd.Api.Endpoints;

public record ImportsSettingsRequest(bool Enabled);

/// <summary>The one Admin switch for every Import button and import endpoint. On unless an Admin turns it off.</summary>
public static class ImportSwitch
{
    public const string Key = "imports.enabled";

    public static async Task<bool> OnAsync(TorqdDb db) =>
        await db.Settings.AsNoTracking().Where(x => x.Key == Key).Select(x => x.Value).FirstOrDefaultAsync() != "false";

    /// <summary>Refuses the request while imports are turned off.</summary>
    public static TBuilder ImportsOn<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder
    {
        builder.AddEndpointFilter(async (ctx, next) =>
        {
            var db = ctx.HttpContext.RequestServices.GetRequiredService<TorqdDb>();
            if (!await OnAsync(db)) return Validate.Problem("Imports are turned off. An Admin can turn them on in Admin · Imports.", 403);
            return await next(ctx);
        });
        return builder;
    }
}

/// <summary>Import file / Import folder on Work instructions, Procedures, Filled forms and Inspection requests. One file per request; names are kept exactly.</summary>
public static class ImportEndpoints
{
    /// <summary>Sequfloh's attachment types (work instructions, procedures, inspection request files).</summary>
    public static readonly string[] AttachmentTypes = [".png", ".jpg", ".jpeg", ".gif", ".webp", ".pdf", ".txt", ".csv", ".xlsx", ".docx"];
    /// <summary>Sequfloh's completed-form types.</summary>
    public static readonly string[] CompletedFormTypes = [".xlsx", ".xlsm", ".xls", ".csv", ".docx", ".doc", ".pdf"];
    const long AttachmentMax = 10L * 1024 * 1024, FormMax = 20L * 1024 * 1024;
    public const string InspectionScope = "inspection";

    static readonly Dictionary<string, string> FilledSections = new()
    {
        [FormKind.Validation] = "Validation", [FormKind.Development] = "Development", [FormKind.SaltSpray] = "Salt Spray Test Reports", [FormKind.Supplier] = "Supplier Comparisons",
    };

    static string? Check(IFormFile file, string[] types, long max)
    {
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!types.Contains(ext)) return $"File type not accepted here ({(ext == "" ? "no extension" : ext)}).";
        if (file.Length == 0) return "The file is empty.";
        if (file.Length > max) return $"Larger than {max / 1024 / 1024} MB.";
        return null;
    }

    static async Task<(IFormFile? File, IFormCollection? Form, IResult? Error)> ReadAsync(HttpRequest request, string[] types, long max, CancellationToken ct)
    {
        if (!request.HasFormContentType) return (null, null, Validate.Problem("Send the file as a form upload."));
        var form = await request.ReadFormAsync(ct);
        var file = form.Files.GetFile("file");
        if (file is null) return (null, form, Validate.Problem("Choose a file."));
        if (Check(file, types, max) is { } bad) return (null, form, Validate.Problem(bad));
        var name = Path.GetFileName(file.FileName);
        if (FileNames.Problem(name) is { } bad2) return (null, form, Validate.Problem(bad2));
        return (file, form, null);
    }

    public static void MapImports(this WebApplication app)
    {
        app.MapGet("/api/admin/imports", async (TorqdDb db) => new { enabled = await ImportSwitch.OnAsync(db) }).RequireAny(Permissions.SettingsManage);
        app.MapPut("/api/admin/imports", async (ImportsSettingsRequest req, TorqdDb db, AuditTrail audit) =>
        {
            var s = await db.Settings.FirstOrDefaultAsync(x => x.Key == ImportSwitch.Key);
            var v = req.Enabled ? "true" : "false";
            if (s is null) db.Settings.Add(new AppSetting { Key = ImportSwitch.Key, Value = v }); else s.Value = v;
            await db.SaveChangesAsync();
            await audit.RecordAsync("setting", "imports", ImportSwitch.Key, req.Enabled ? "Turned imports on" : "Turned imports off");
            return Results.Ok(new { enabled = req.Enabled });
        }).RequireAny(Permissions.SettingsManage);

        // ---------- Work instructions: each file becomes its own Draft work instruction ----------
        // The number and title are the file name without its extension, as typed when the file was saved; the revision is left blank for the person to type.
        app.MapPost("/api/eng/wi/import", async (HttpRequest request, TorqdDb db, IFileStore store, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            var (file, form, err) = await ReadAsync(request, AttachmentTypes, AttachmentMax, ct);
            if (err is not null) return err;
            var name = Path.GetFileName(file!.FileName);
            var baseName = Path.GetFileNameWithoutExtension(name).Trim();
            if (baseName.Length is 0 or > 100) return Validate.Problem("The file name can't be used as a work instruction number (1 to 100 characters).");
            Guid? lineId = Guid.TryParse(form!["lineId"], out var lid) ? lid : null;
            if (lineId is { } l0 && !await db.ProductLines.AnyAsync(l => l.Id == l0, ct)) return Validate.Problem("That product line doesn't exist.");
            // Optional. With no folder the import stays at the top of the list, as it always has. The number and title are still the file name without its extension, and the revision stays blank.
            Guid? folderId = Guid.TryParse(form["folderId"], out var fid) ? fid : null;
            if (folderId is { } f0 && !await db.WorkInstructionFolders.AnyAsync(f => f.Id == f0, ct)) return Validate.Problem("That folder doesn't exist.");
            var key = baseName.ToLowerInvariant();
            if (await db.WorkInstructions.AnyAsync(x => x.NumberKey == key, ct)) return Validate.Problem("A work instruction with this number is already here. Nothing was changed.", 409);
            var me = (await current.GetAsync())?.DisplayName;
            var (sk, size) = await DrawingEndpoints.StoreAsync(store, file, ct);
            var w = new WorkInstruction { Number = baseName, NumberKey = key, Title = baseName, ProductLineId = lineId, FolderId = folderId, CreatedByName = me, UpdatedByName = me };
            w.Revisions.Add(new WorkInstructionRevision { Seq = 1, Revision = "", FileName = name, StorageKey = sk, ContentType = FileNames.ContentType(name), Size = size, CreatedByName = me, Note = "Imported" });
            db.WorkInstructions.Add(w);
            await db.SaveChangesAsync(ct);
            await audit.RecordAsync("create", "work-instruction", w.Id.ToString(), $"Imported work instruction {w.Number}");
            return Results.Ok(new { id = w.Id, outcome = "created" });
        }).RequireAny(Permissions.WiEdit).ImportsOn();

        // ---------- Procedures: into the File Room folder chosen in Document settings (no second procedures system) ----------
        app.MapPost("/api/eng/docs/procedures/import", async (HttpRequest request, TorqdDb db, DocumentApproval docs, FileService files, CurrentUser current, CancellationToken ct) =>
        {
            await docs.EnsureDefaultsAsync();
            var folderId = await docs.GetGuidSettingAsync(EngDocSettings.ProceduresFolderKey);
            if (folderId is null || !await db.Folders.AnyAsync(f => f.Id == folderId, ct)) return Validate.Problem("No Procedures folder is chosen. An Admin picks it in Admin · Document settings.", 409);
            var (file, _, err) = await ReadAsync(request, AttachmentTypes, AttachmentMax, ct);
            if (err is not null) return err;
            await using var s = file!.OpenReadStream();
            var r = await files.AddAsync(folderId, Path.GetFileName(file.FileName), s, AddMode.New, await FileEndpoints.ActorAsync(current), "Imported in Procedures", ct);
            if (r.File is null || r.Outcome != "created") return Validate.Problem(r.Message ?? "A file with that name is already in the Procedures folder. Nothing was changed.", 409);
            return Results.Ok(new { id = r.File.Id, outcome = r.Outcome });
        }).RequireAny(Permissions.FilesUpload).ImportsOn();

        // ---------- Filled forms: completed forms saved straight into a section ----------
        // Reference is the folder the file came from when a folder is imported, and blank for single files.
        app.MapPost("/api/forms/filled/import", async (HttpRequest request, IServiceProvider sp, TorqdDb db, FileService files, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            var (file, form, err) = await ReadAsync(request, CompletedFormTypes, FormMax, ct);
            if (err is not null) return err;
            var kind = form!["kind"].ToString();
            if (!FilledSections.TryGetValue(kind, out var label)) return Validate.Problem("Pick the section to import into (Validation, Development, Salt Spray Test Reports or Supplier Comparisons).");
            var folder = form["folder"].ToString().Trim();
            if (folder.Length > 200) return Validate.Problem("That folder path is too long (200 characters at most).");
            var actor = await FileEndpoints.ActorAsync(current);
            var templateId = await FilledImport.PlaceholderAsync(sp, kind, label, actor, "Holds the completed forms imported into Filled Forms. Not a real blank.");
            var name = Path.GetFileName(file!.FileName);
            var nameKey = FileNames.Key(name);
            var reference = folder == "" ? null : folder;
            var dup = await (from ff in db.FilledForms join f in db.Files on ff.FileId equals f.Id
                             where ff.TemplateId == templateId && ff.Reference == reference && f.NameKey == nameKey select ff.Id).AnyAsync(ct);
            if (dup) return Validate.Problem("This completed form is already here. Nothing was changed.", 409);
            var filled = new FilledForm { TemplateId = templateId, Reference = reference, TemplateVersion = 1, CreatedByName = actor.Name, UpdatedByName = actor.Name };
            await using var s = file.OpenReadStream();
            var r = await files.AddOwnedAsync(FileScope.Filled, filled.Id, null, name, s, actor, "Imported in Filled Forms", ct);
            if (r.File is null) return Validate.Problem(r.Message ?? "Couldn't import it.");
            filled.FileId = r.File.Id;
            db.FilledForms.Add(filled);
            // A completed Validation or Development form is locked from the moment it is imported.
            var locksNow = RecordLock.AppliesTo(kind);
            if (locksNow) await RecordLock.LockFilledAsync(db, filled, actor.Name);
            await db.SaveChangesAsync(ct);
            await audit.RecordAsync("create", "filled-form", filled.Id.ToString(), locksNow ? $"Imported completed form {name} (locked)" : $"Imported completed form {name}");
            return Results.Ok(new { id = filled.Id, outcome = "created" });
        }).RequireAny(Permissions.FormsFill).ImportsOn();

        // ---------- Inspection request attachments ----------
        var ig = app.MapGroup("/api/inspections/{id:guid}/files");
        ig.MapGet("", async (Guid id, TorqdDb db) =>
            Results.Ok(await db.Files.AsNoTracking().Where(f => f.Scope == InspectionScope && f.OwnerId == id).OrderBy(f => f.NameKey)
                .Select(f => new { f.Id, f.Name, f.Size, f.CreatedAt, f.CreatedByName }).ToListAsync()))
            .RequireAny(Permissions.InspView);
        ig.MapGet("/{fileId:guid}", async (Guid id, Guid fileId, bool? inline, TorqdDb db, IFileStore store, CancellationToken ct) =>
        {
            var f = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == fileId && x.Scope == InspectionScope && x.OwnerId == id, ct);
            if (f is null) return Results.NotFound();
            var v = await db.FileVersions.AsNoTracking().FirstAsync(x => x.FileId == f.Id && x.Number == f.CurrentVersion, ct);
            return Results.File(await store.OpenReadAsync(v.StorageKey, ct), f.ContentType, inline == true ? null : f.Name);
        }).RequireAny(Permissions.InspView);
        ig.MapPost("", async (Guid id, HttpRequest request, TorqdDb db, FileService files, CurrentUser current, CancellationToken ct) =>
        {
            var req = await db.InspectionRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (req is null) return Results.NotFound();
            var (file, _, err) = await ReadAsync(request, AttachmentTypes, AttachmentMax, ct);
            if (err is not null) return err;
            await using var s = file!.OpenReadStream();
            var r = await files.AddOwnedAsync(InspectionScope, id, null, Path.GetFileName(file.FileName), s, await FileEndpoints.ActorAsync(current), $"Attached to {req.Number}", ct);
            if (r.File is null || r.Outcome != "created") return Validate.Problem(r.Message ?? "Couldn't attach it.", r.Outcome == "conflict" ? 409 : 400);
            return Results.Ok(new { id = r.File.Id, outcome = "created" });
        }).RequireAny(Permissions.InspCreate, Permissions.InspManage).ImportsOn();
    }
}
