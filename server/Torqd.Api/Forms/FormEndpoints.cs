using System.IO.Compression;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Files;
using Torqd.Api.Services;

namespace Torqd.Api.Forms;

public record FormSave(string Title, string Kind, string? Category, string? Description, bool IsRetired);
public record FillRequest(Guid? WorkOrderId, string? Reference, string? FileName = null);
public record FilledSave(string? Reference, DateTime? UpdatedAt);
public record FormNote(string? Note);
public record AssignRequest(Guid ProductLineId, Guid TemplateId);
public record SaveToFilesRequest(Guid? FolderId, bool AsNewVersion = false, string? FileName = null);

/// <summary>The Forms library: blanks, filled copies saved alongside them, copy to reuse, submit and sign-off, product-line assignments and form packages.</summary>
public static class FormEndpoints
{
    public static void MapForms(this WebApplication app)
    {
        var g = app.MapGroup("/api/forms");

        // ---------- Blank forms ----------
        g.MapGet("", async (string? q, string? kind, bool? retired, TorqdDb db) =>
        {
            var t = db.FormTemplates.AsNoTracking().AsQueryable();
            if (retired != true) t = t.Where(x => !x.IsRetired);
            if (!string.IsNullOrWhiteSpace(kind)) t = t.Where(x => x.Kind == kind);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{SystemEndpoints.EscapeLike(q.Trim())}%";
                t = t.Where(x => EF.Functions.ILike(x.Title, like, "\\") || EF.Functions.ILike(x.Category ?? "", like, "\\") || EF.Functions.ILike(x.Description ?? "", like, "\\"));
            }
            var list = await t.OrderBy(x => x.SortOrder).ThenBy(x => x.TitleKey).Take(3000).ToListAsync();
            return Results.Ok(await RowsAsync(db, list));
        }).RequireAny(Permissions.FormsView, Permissions.WoView);

        g.MapGet("/{id:guid}", async (Guid id, TorqdDb db) =>
        {
            var t = await db.FormTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (t is null) return Results.NotFound();
            var row = (await RowsAsync(db, [t]))[0];
            var versions = await db.FileVersions.AsNoTracking().Where(v => v.FileId == t.FileId).OrderByDescending(v => v.Number)
                .Select(v => new { v.Number, v.Size, v.UploadedAt, v.UploadedByName, v.Note }).ToListAsync();
            var filled = await FilledQuery(db, db.FilledForms.AsNoTracking().Where(f => f.TemplateId == id)).Take(300).ToListAsync();
            var lines = await db.FormAssignments.AsNoTracking().Where(a => a.TemplateId == id)
                .Join(db.ProductLines, a => a.ProductLineId, l => l.Id, (a, l) => new { l.Id, l.Name, a.AssignedByName, a.AssignedAt }).OrderBy(x => x.Name).ToListAsync();
            return Results.Ok(new { template = row, t.Description, versions, filled, assignedLines = lines });
        }).RequireAny(Permissions.FormsView);

        g.MapPost("", async (HttpRequest request, TorqdDb db, FileService files, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) return Validate.Problem("Send the blank as a form upload.");
            var form = await request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file");
            if (file is null) return Validate.Problem("Choose the blank form's file.");
            var save = new FormSave(form["title"].ToString(), form["kind"].ToString(), form["category"], form["description"], false);
            if (Check(save) is { } err) return Validate.Problem(err);
            if (await db.FormTemplates.AnyAsync(x => x.TitleKey == save.Title.Trim().ToLowerInvariant(), ct)) return Validate.Problem("A blank form with that title already exists.", 409);
            var me = await FileEndpoints.ActorAsync(current);
            await using var s = file.OpenReadStream();
            var (t, error) = await CreateAsync(db, files, save, Path.GetFileName(file.FileName), s, me, ct);
            if (t is null) return Validate.Problem(error!);
            await audit.RecordAsync("create", "form", t.Id.ToString(), $"Added blank form {t.Title}");
            return Results.Created($"/api/forms/{t.Id}", new { id = t.Id });
        }).RequireAny(Permissions.FormsManage);

        g.MapPut("/{id:guid}", async (Guid id, FormSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var t = await db.FormTemplates.FirstOrDefaultAsync(x => x.Id == id);
            if (t is null) return Results.NotFound();
            if (Check(req) is { } err) return Validate.Problem(err);
            var key = req.Title.Trim().ToLowerInvariant();
            if (await db.FormTemplates.AnyAsync(x => x.TitleKey == key && x.Id != id)) return Validate.Problem("Another blank form already has that title.", 409);
            if (!FormKind.Assignable(req.Kind) && await db.FormAssignments.AnyAsync(a => a.TemplateId == id))
                return Validate.Problem("This form is assigned to product lines. Remove those assignments before making it a general form.", 409);
            t.Title = req.Title.Trim(); t.TitleKey = key; t.Kind = req.Kind; t.Category = Clean(req.Category); t.Description = Clean(req.Description); t.IsRetired = req.IsRetired;
            t.UpdatedAt = DateTime.UtcNow; t.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "form", id.ToString(), $"Edited blank form {t.Title}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.FormsManage);

        g.MapPut("/order", async (List<Guid> ids, TorqdDb db) =>
        {
            var all = await db.FormTemplates.Where(t => ids.Contains(t.Id)).ToListAsync();
            for (var i = 0; i < ids.Count; i++) if (all.FirstOrDefault(t => t.Id == ids[i]) is { } t) t.SortOrder = i + 1;
            await db.SaveChangesAsync();
            return Results.Ok();
        }).RequireAny(Permissions.FormsManage);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, FileService files, AuditTrail audit, CancellationToken ct) =>
        {
            var t = await db.FormTemplates.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (t is null) return Results.NotFound();
            if (await db.FilledForms.AnyAsync(f => f.TemplateId == id, ct)) return Validate.Problem("This blank has filled copies. Retire it instead so they keep their blank.", 409);
            var file = await db.Files.FirstAsync(f => f.Id == t.FileId, ct);
            db.FormTemplates.Remove(t);
            await db.SaveChangesAsync(ct);
            await files.DeleteFileAsync(file, ct);
            await audit.RecordAsync("delete", "form", id.ToString(), $"Deleted blank form {t.Title}");
            return Results.NoContent();
        }).RequireAny(Permissions.FormsManage);

        // A new version of the blank. Filled copies already started keep the version they began from.
        g.MapPost("/{id:guid}/version", async (Guid id, HttpRequest request, TorqdDb db, FileService files, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            var t = await db.FormTemplates.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (t is null) return Results.NotFound();
            var f = await db.Files.FirstAsync(x => x.Id == t.FileId, ct);
            if (!request.HasFormContentType || (await request.ReadFormAsync(ct)).Files.GetFile("file") is not { } up) return Validate.Problem("Choose the new version's file.");
            if (!string.Equals(FileNames.Extension(up.FileName), FileNames.Extension(f.Name), StringComparison.OrdinalIgnoreCase))
                return Validate.Problem($"Upload a .{FileNames.Extension(f.Name)} file to add a version of {f.Name}.");
            await using var s = up.OpenReadStream();
            var r = await files.AddVersionAsync(f, s, await FileEndpoints.ActorAsync(current), "New version of the blank", ct);
            if (r.Outcome != "versioned") return Validate.Problem(r.Message ?? "Couldn't save it.", 409);
            t.UpdatedAt = DateTime.UtcNow; t.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync(ct);
            await audit.RecordAsync("edit", "form", id.ToString(), $"Added version {f.CurrentVersion} of blank form {t.Title}");
            return Results.Ok(new { id, version = f.CurrentVersion });
        }).RequireAny(Permissions.FormsManage);

        g.MapGet("/{id:guid}/content", async (Guid id, int? v, bool? inline, TorqdDb db, IFileStore store, HttpResponse response, CancellationToken ct) =>
        {
            var fid = await db.FormTemplates.Where(x => x.Id == id).Select(x => (Guid?)x.FileId).FirstOrDefaultAsync(ct);
            return fid is null ? Results.NotFound() : await ServeAsync(db, store, response, fid.Value, v, inline == true, ct);
        }).RequireAny(Permissions.FormsView);

        g.MapGet("/{id:guid}/preview", async (Guid id, int? v, TorqdDb db, IFileStore store, CancellationToken ct) =>
        {
            var fid = await db.FormTemplates.Where(x => x.Id == id).Select(x => (Guid?)x.FileId).FirstOrDefaultAsync(ct);
            return fid is null ? Results.NotFound() : await PreviewAsync(db, store, fid.Value, v, ct);
        }).RequireAny(Permissions.FormsView);

        g.MapPost("/{id:guid}/fill", async (Guid id, FillRequest req, TorqdDb db, FormsService forms, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            var t = await db.FormTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (t is null) return Results.NotFound();
            if (t.IsRetired) return Validate.Problem("This blank is retired.", 409);
            if (req.WorkOrderId is not null && !await current.HasAsync(Permissions.WoWork)) return Validate.Problem("Filling a form on a work order needs permission to work orders.", 403);
            var (f, err) = await forms.FillAsync(t, req.WorkOrderId, req.Reference, await FileEndpoints.ActorAsync(current), ct, req.FileName);
            if (f is null) return Validate.Problem(err!, FileNames.IsNameProblem(err) ? 400 : 409);
            var filledName = await db.Files.Where(x => x.Id == f.FileId).Select(x => x.Name).FirstAsync(ct);
            await audit.RecordAsync("create", "filled-form", f.Id.ToString(), $"Started a filled {t.Title} as {filledName}");
            return Results.Created($"/api/forms/filled/{f.Id}", new { id = f.Id, fileId = f.FileId });
        }).RequireAny(Permissions.FormsFill);

        // ---------- Filled forms ----------
        g.MapGet("/filled", async (Guid? templateId, string? status, Guid? workOrderId, string? q, string? kind, TorqdDb db) =>
        {
            var f = db.FilledForms.AsNoTracking().AsQueryable();
            if (templateId is { } t) f = f.Where(x => x.TemplateId == t);
            if (!string.IsNullOrWhiteSpace(kind)) f = f.Where(x => db.FormTemplates.Any(t3 => t3.Id == x.TemplateId && t3.Kind == kind));
            if (workOrderId is { } w) f = f.Where(x => x.WorkOrderId == w);
            if (!string.IsNullOrWhiteSpace(status)) f = f.Where(x => x.Status == status);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{SystemEndpoints.EscapeLike(q.Trim())}%";
                f = f.Where(x => EF.Functions.ILike(x.Reference ?? "", like, "\\")
                    || db.FormTemplates.Any(t2 => t2.Id == x.TemplateId && EF.Functions.ILike(t2.Title, like, "\\"))
                    || db.WorkOrders.Any(w2 => w2.Id == x.WorkOrderId && EF.Functions.ILike(w2.Number, like, "\\")));
            }
            return Results.Ok(await FilledQuery(db, f).ToListAsync());
        }).RequireAny(Permissions.FormsView);

        g.MapGet("/filled/{id:guid}", async (Guid id, TorqdDb db) =>
        {
            var row = await FilledQuery(db, db.FilledForms.AsNoTracking().Where(f => f.Id == id)).FirstOrDefaultAsync();
            if (row is null) return Results.NotFound();
            var versions = await db.FileVersions.AsNoTracking().Where(v => v.FileId == row.FileId).OrderByDescending(v => v.Number)
                .Select(v => new { v.Number, v.Size, v.UploadedAt, v.UploadedByName, v.Note }).ToListAsync();
            var f = await db.FilledForms.AsNoTracking().FirstAsync(x => x.Id == id);
            var copiedFrom = f.CopiedFromId is { } c ? await db.FilledForms.Where(x => x.Id == c).Select(x => new { x.Id, x.Reference }).FirstOrDefaultAsync() : null;
            var saved = f.SavedFileId is { } sf ? await db.Files.AsNoTracking().Where(x => x.Id == sf && x.Scope == FileScope.Files)
                .Select(x => new { x.Id, x.Name, x.FolderId, folderName = db.Folders.Where(d => d.Id == x.FolderId).Select(d => d.Name).FirstOrDefault() }).FirstOrDefaultAsync() : null;
            return Results.Ok(new { filled = row, versions, f.SignOffNote, copiedFrom, savedTo = saved });
        }).RequireAny(Permissions.FormsView);

        g.MapPut("/filled/{id:guid}", async (Guid id, FilledSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var f = await db.FilledForms.FirstOrDefaultAsync(x => x.Id == id);
            if (f is null) return Results.NotFound();
            if (f.LockedAt is not null) return Validate.Problem(RecordLock.Message, 409);
            if ((req.Reference?.Length ?? 0) > 200) return Validate.Problem("The reference is too long.");
            if (StaleSave.IfStale(req.UpdatedAt, f.UpdatedAt) is { } stale) return stale;
            f.Reference = Clean(req.Reference); f.UpdatedAt = DateTime.UtcNow; f.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "filled-form", id.ToString(), "Edited a filled form's reference");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.FormsFilledEdit);

        g.MapPost("/filled/{id:guid}/copy", async (Guid id, FillRequest req, TorqdDb db, FormsService forms, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            var src = await db.FilledForms.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (src is null) return Results.NotFound();
            if (req.WorkOrderId is not null && !await current.HasAsync(Permissions.WoWork)) return Validate.Problem("Filling a form on a work order needs permission to work orders.", 403);
            var (f, err) = await forms.ReuseAsync(src, req.WorkOrderId, req.Reference, await FileEndpoints.ActorAsync(current), ct, req.FileName);
            if (f is null) return Validate.Problem(err!, FileNames.IsNameProblem(err) ? 400 : 409);
            await audit.RecordAsync("create", "filled-form", f.Id.ToString(), "Copied a filled form to reuse");
            return Results.Created($"/api/forms/filled/{f.Id}", new { id = f.Id, fileId = f.FileId });
        }).RequireAny(Permissions.FormsFill);

        // Submitting (Mark complete) a Validation or Development form locks it for everyone, Admin included. There is no unlock.
        g.MapPost("/filled/{id:guid}/submit", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var f = await db.FilledForms.FirstOrDefaultAsync(x => x.Id == id);
            if (f is null) return Results.NotFound();
            if (f.LockedAt is not null) return Validate.Problem("This form is already complete and locked.", 409);
            if (f.Status != FilledStatus.Draft) return Validate.Problem($"Can't do that while the form is {f.Status.ToLowerInvariant()}.", 409);
            var kind = await db.FormTemplates.Where(t => t.Id == f.TemplateId).Select(t => t.Kind).FirstAsync();
            var me = (await current.GetAsync())?.DisplayName;
            f.Status = FilledStatus.Submitted; f.SubmittedAt = DateTime.UtcNow; f.SubmittedByName = me;
            var locks = RecordLock.AppliesTo(kind);
            if (locks) await RecordLock.LockFilledAsync(db, f, me, f.SubmittedAt);
            f.UpdatedAt = DateTime.UtcNow; f.UpdatedByName = me;
            await db.SaveChangesAsync();
            await audit.RecordAsync(locks ? "lock" : "edit", "filled-form", id.ToString(), locks ? "Marked complete. The form is now locked and can't be changed by anyone" : "Submitted a filled form");
            return Results.Ok(new { id, status = f.Status, locked = locks });
        }).RequireAny(Permissions.FormsFill, Permissions.WoWork);

        g.MapPost("/filled/{id:guid}/signoff", (Guid id, FormNote req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
            (req.Note?.Length ?? 0) > 1000 ? Task.FromResult(Validate.Problem("The note is too long.")) :
            Move(db, current, audit, id, [FilledStatus.Submitted], "Signed off", (f, me) => { f.Status = FilledStatus.SignedOff; f.SignedOffAt = DateTime.UtcNow; f.SignedOffByName = me; f.SignOffNote = Clean(req.Note); }))
            .RequireAny(Permissions.FormsSignOff);

        g.MapPost("/filled/{id:guid}/reopen", (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
            Move(db, current, audit, id, [FilledStatus.Submitted, FilledStatus.SignedOff], "Reopened", (f, _) =>
            {
                f.Status = FilledStatus.Draft; f.SubmittedAt = null; f.SubmittedByName = null; f.SignedOffAt = null; f.SignedOffByName = null; f.SignOffNote = null;
            })).RequireAny(Permissions.FormsSignOff);

        g.MapPost("/filled/{id:guid}/version", async (Guid id, HttpRequest request, TorqdDb db, FileService files, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            var ff = await db.FilledForms.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (ff is null) return Results.NotFound();
            if (ff.LockedAt is not null) return Validate.Problem(RecordLock.Message, 409);
            if (ff.Status != FilledStatus.Draft) return Validate.Problem($"This form is {ff.Status.ToLowerInvariant()}. Reopen it to change it.", 409);
            var f = await db.Files.FirstAsync(x => x.Id == ff.FileId, ct);
            if (!request.HasFormContentType || (await request.ReadFormAsync(ct)).Files.GetFile("file") is not { } up) return Validate.Problem("Choose the filled file.");
            if (!string.Equals(FileNames.Extension(up.FileName), FileNames.Extension(f.Name), StringComparison.OrdinalIgnoreCase))
                return Validate.Problem($"Upload a .{FileNames.Extension(f.Name)} file to replace {f.Name}.");
            await using var s = up.OpenReadStream();
            var r = await files.AddVersionAsync(f, s, await FileEndpoints.ActorAsync(current), "Uploaded filled copy", ct);
            if (r.Outcome != "versioned") return Validate.Problem(r.Message ?? "Couldn't save it.", 409);
            ff.UpdatedAt = DateTime.UtcNow; ff.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync(ct);
            await audit.RecordAsync("edit", "filled-form", id.ToString(), $"Saved version {f.CurrentVersion} of a filled form");
            return Results.Ok(new { id, version = f.CurrentVersion });
        }).RequireAny(Permissions.FormsFilledEdit);

        // Save a completed form into the File Explorer, in the folder the person picks, under its exact name. The work order keeps its own copy and link.
        g.MapPost("/filled/{id:guid}/save-to-files", async (Guid id, SaveToFilesRequest req, TorqdDb db, IFileStore store, FileService files, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            if (!await current.HasAsync(Permissions.FilesUpload)) return Validate.Problem("Saving into Files needs permission to upload files.", 403);
            var ff = await db.FilledForms.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (ff is null) return Results.NotFound();
            if (req.FolderId is { } fo && !await db.Folders.AnyAsync(x => x.Id == fo, ct)) return Validate.Problem("That folder doesn't exist.", 404);
            var f = await db.Files.AsNoTracking().FirstAsync(x => x.Id == ff.FileId, ct);
            var (name, nameErr) = FileNames.WithTypedName(f.Name, req.FileName);
            if (nameErr is not null) return Validate.Problem(nameErr);
            var v = await db.FileVersions.AsNoTracking().FirstAsync(x => x.FileId == f.Id && x.Number == f.CurrentVersion, ct);
            var ms = new MemoryStream();
            await using (var src = await store.OpenReadAsync(v.StorageKey, ct)) await src.CopyToAsync(ms, ct);
            ms.Position = 0;
            var me = await FileEndpoints.ActorAsync(current);
            var r = await files.AddAsync(req.FolderId, name!, ms, req.AsNewVersion ? AddMode.Version : AddMode.New, me, "Saved from a completed form", ct);
            if (r.Outcome == "conflict") return Results.Json(new { error = $"{name} is already in that folder.", conflict = true, existingFileId = r.File?.Id }, statusCode: 409);
            if (r.File is null || r.Outcome is not ("created" or "versioned")) return Validate.Problem(r.Message ?? "Couldn't save it there.", 409);
            if (ff.LockedAt is not null) r.File.LockedAt = ff.LockedAt; // the copy of a completed Validation or Development form is locked too
            ff.SavedFileId = r.File.Id; ff.UpdatedAt = DateTime.UtcNow; ff.UpdatedByName = me.Name;
            await db.SaveChangesAsync(ct);
            await audit.RecordAsync("create", "file", r.File.Id.ToString(), $"Saved completed form {name} to Files");
            return Results.Ok(new { fileId = r.File.Id, outcome = r.Outcome, version = r.File.CurrentVersion, fileName = r.File.Name });
        }).RequireAny(Permissions.FormsFill, Permissions.WoWork);

        g.MapGet("/filled/{id:guid}/content", async (Guid id, int? v, bool? inline, TorqdDb db, IFileStore store, HttpResponse response, CancellationToken ct) =>
        {
            var fid = await db.FilledForms.Where(x => x.Id == id).Select(x => (Guid?)x.FileId).FirstOrDefaultAsync(ct);
            return fid is null ? Results.NotFound() : await ServeAsync(db, store, response, fid.Value, v, inline == true, ct);
        }).RequireAny(Permissions.FormsView, Permissions.WoView);

        g.MapGet("/filled/{id:guid}/preview", async (Guid id, int? v, TorqdDb db, IFileStore store, CancellationToken ct) =>
        {
            var fid = await db.FilledForms.Where(x => x.Id == id).Select(x => (Guid?)x.FileId).FirstOrDefaultAsync(ct);
            return fid is null ? Results.NotFound() : await PreviewAsync(db, store, fid.Value, v, ct);
        }).RequireAny(Permissions.FormsView, Permissions.WoView);

        g.MapDelete("/filled/{id:guid}", async (Guid id, TorqdDb db, FileService files, AuditTrail audit, CancellationToken ct) =>
        {
            var ff = await db.FilledForms.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (ff is null) return Results.NotFound();
            if (ff.LockedAt is not null) return Validate.Problem(RecordLock.Message, 409);
            var f = await db.Files.FirstAsync(x => x.Id == ff.FileId, ct);
            await files.DeleteFileAsync(f, ct); // the filled record goes with its file
            await audit.RecordAsync("delete", "filled-form", id.ToString(), $"Deleted a filled {f.Name}");
            return Results.NoContent();
        }).RequireAny(Permissions.FormsDelete);

        // ---------- Product-line assignments (set by people only) ----------
        g.MapGet("/assignments", async (TorqdDb db) =>
        {
            var lines = await db.ProductLines.AsNoTracking().OrderBy(l => l.SortOrder).ThenBy(l => l.NameKey).ToListAsync();
            var rows = await db.FormAssignments.AsNoTracking()
                .Join(db.FormTemplates, a => a.TemplateId, t => t.Id, (a, t) => new { a.ProductLineId, t.Id, t.Title, t.Kind, t.IsRetired, a.AssignedByName, a.AssignedAt })
                .ToListAsync();
            return Results.Ok(lines.Select(l => new
            {
                lineId = l.Id, lineName = l.Name, l.IsHidden,
                forms = rows.Where(r => r.ProductLineId == l.Id).OrderBy(r => r.Kind).ThenBy(r => r.Title).Select(r => new { r.Id, r.Title, r.Kind, r.IsRetired, r.AssignedByName, r.AssignedAt }),
            }));
        }).RequireAny(Permissions.FormsView, Permissions.FormsAssign);

        g.MapPost("/assignments", async (AssignRequest req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var t = await db.FormTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == req.TemplateId);
            var l = await db.ProductLines.AsNoTracking().FirstOrDefaultAsync(x => x.Id == req.ProductLineId);
            if (t is null || l is null) return Results.NotFound();
            if (!FormKind.Assignable(t.Kind)) return Validate.Problem("Only validation, FAI and development forms are assigned to product lines.");
            if (t.IsRetired) return Validate.Problem("This blank is retired.", 409);
            if (await db.FormAssignments.AnyAsync(a => a.ProductLineId == l.Id && a.TemplateId == t.Id)) return Results.Ok(new { lineId = l.Id, templateId = t.Id });
            db.FormAssignments.Add(new FormAssignment { ProductLineId = l.Id, TemplateId = t.Id, AssignedByName = (await current.GetAsync())?.DisplayName });
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "form", t.Id.ToString(), $"Assigned {t.Title} to {l.Name}");
            return Results.Ok(new { lineId = l.Id, templateId = t.Id });
        }).RequireAny(Permissions.FormsAssign);

        g.MapDelete("/assignments/{lineId:guid}/{templateId:guid}", async (Guid lineId, Guid templateId, TorqdDb db, AuditTrail audit) =>
        {
            var a = await db.FormAssignments.FirstOrDefaultAsync(x => x.ProductLineId == lineId && x.TemplateId == templateId);
            if (a is null) return Results.NoContent();
            db.FormAssignments.Remove(a);
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "form", templateId.ToString(), "Removed a product-line assignment");
            return Results.NoContent();
        }).RequireAny(Permissions.FormsAssign);

        // ---------- Form packages: export blanks as a zip, import them back ----------
        g.MapGet("/export", async (string? ids, TorqdDb db, IFileStore store, CancellationToken ct) =>
        {
            var pick = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => Guid.TryParse(s, out var x) ? x : Guid.Empty).Where(x => x != Guid.Empty).ToList();
            var q = db.FormTemplates.AsNoTracking().AsQueryable();
            q = pick.Count > 0 ? q.Where(t => pick.Contains(t.Id)) : q.Where(t => !t.IsRetired);
            var list = await q.OrderBy(t => t.SortOrder).ThenBy(t => t.TitleKey).ToListAsync(ct);
            var temp = Path.GetTempFileName();
            var manifest = new List<object>();
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Update))
            {
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var t in list)
                {
                    var f = await db.Files.AsNoTracking().FirstAsync(x => x.Id == t.FileId, ct);
                    var v = await db.FileVersions.AsNoTracking().FirstAsync(x => x.FileId == f.Id && x.Number == f.CurrentVersion, ct);
                    // Each blank sits in its own numbered folder so two blanks with the same file name both fit, names untouched.
                    var path = $"forms/{manifest.Count + 1:000}/{f.Name}";
                    used.Add(path);
                    var entry = zip.CreateEntry(path, CompressionLevel.Fastest);
                    await using (var src = await store.OpenReadAsync(v.StorageKey, ct)) await using (var dst = entry.Open()) await src.CopyToAsync(dst, ct);
                    manifest.Add(new { title = t.Title, kind = t.Kind, category = t.Category, description = t.Description, file = path });
                }
                var m = zip.CreateEntry("torqd-forms.json");
                await using var ms = m.Open();
                await JsonSerializer.SerializeAsync(ms, new { format = "torqd-forms", version = 1, forms = manifest }, cancellationToken: ct);
            }
            var bytes = await File.ReadAllBytesAsync(temp, ct);
            File.Delete(temp);
            return Results.File(bytes, "application/zip", "forms-package.zip");
        }).RequireAny(Permissions.FormsManage);

        g.MapPost("/import", async (HttpRequest request, TorqdDb db, FileService files, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) return Validate.Problem("Send the package as a form upload.");
            var form = await request.ReadFormAsync(ct);
            var up = form.Files.GetFile("file");
            if (up is null) return Validate.Problem("Choose a forms package (.zip).");
            var confirm = form["confirm"] == "true";
            ZipArchive zip;
            var ms = new MemoryStream();
            await up.CopyToAsync(ms, ct); ms.Position = 0;
            try { zip = new ZipArchive(ms, ZipArchiveMode.Read); } catch { return Validate.Problem("That isn't a zip file."); }
            using var _ = zip;
            var items = new List<(string title, string kind, string? category, string? description, ZipArchiveEntry entry)>();
            var man = zip.GetEntry("torqd-forms.json");
            if (man is not null)
            {
                using var doc = await JsonDocument.ParseAsync(man.Open(), cancellationToken: ct);
                foreach (var e in doc.RootElement.GetProperty("forms").EnumerateArray())
                {
                    var file = e.GetProperty("file").GetString() ?? "";
                    var entry = zip.GetEntry(file);
                    if (entry is null) continue;
                    string? Str(string n) => e.TryGetProperty(n, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
                    items.Add((Str("title") ?? entry.Name, FormKind.All.Contains(Str("kind")) ? Str("kind")! : FormKind.General, Str("category"), Str("description"), entry));
                }
            }
            else
            {
                // A plain zip of files: each file becomes a general blank titled with its file name, exactly as named.
                foreach (var entry in zip.Entries.Where(x => x.Name.Length > 0 && !x.FullName.StartsWith("__MACOSX/") && !x.Name.StartsWith("._")))
                    items.Add((entry.Name, FormKind.General, null, null, entry));
            }
            if (items.Count > 500) return Validate.Problem("A package can hold up to 500 forms.");
            var existing = (await db.FormTemplates.Select(t => t.TitleKey).ToListAsync(ct)).ToHashSet();
            var seen = new HashSet<string>();
            var outcomes = new List<object>();
            var me = await FileEndpoints.ActorAsync(current);
            var created = 0;
            foreach (var it in items)
            {
                var key = it.title.Trim().ToLowerInvariant();
                var problem = Check(new FormSave(it.title, it.kind, it.category, it.description, false)) ?? FileNames.Problem(it.entry.Name)
                    ?? (existing.Contains(key) ? "A blank with this title already exists; it is left as is." : null)
                    ?? (!seen.Add(key) ? "This title is in the package twice." : null);
                if (problem is not null) { outcomes.Add(new { title = it.title, fileName = it.entry.Name, kind = it.kind, outcome = "skip", message = problem }); continue; }
                if (confirm)
                {
                    await using var s = it.entry.Open();
                    var buf = new MemoryStream(); await s.CopyToAsync(buf, ct); buf.Position = 0;
                    var (t, err) = await CreateAsync(db, files, new FormSave(it.title, it.kind, it.category, it.description, false), it.entry.Name, buf, me, ct);
                    if (t is null) { outcomes.Add(new { title = it.title, fileName = it.entry.Name, kind = it.kind, outcome = "skip", message = err }); continue; }
                    created++;
                }
                outcomes.Add(new { title = it.title, fileName = it.entry.Name, kind = it.kind, outcome = confirm ? "created" : "new", message = (string?)null });
            }
            if (confirm && created > 0) await audit.RecordAsync("create", "form", "", $"Imported {created} blank form(s) from a package");
            return Results.Ok(new { confirmed = confirm, created, items = outcomes });
        }).RequireAny(Permissions.FormsManage).ImportsOn();
    }

    // ---------- helpers ----------

    public record FilledRow(Guid Id, Guid TemplateId, string TemplateTitle, string TemplateKind, Guid FileId, string FileName, int Version, Guid? WorkOrderId, string? WorkOrderNumber,
        string? Reference, string Status, int TemplateVersion, Guid? CopiedFromId, DateTime CreatedAt, string? CreatedByName, DateTime UpdatedAt, string? UpdatedByName,
        DateTime? SubmittedAt, string? SubmittedByName, DateTime? SignedOffAt, string? SignedOffByName, DateTime? LockedAt, string? LockedByName);

    public static IQueryable<FilledRow> FilledQuery(TorqdDb db, IQueryable<FilledForm> q) =>
        from f in q
        join t in db.FormTemplates on f.TemplateId equals t.Id
        join file in db.Files on f.FileId equals file.Id
        orderby f.UpdatedAt descending
        select new FilledRow(f.Id, t.Id, t.Title, t.Kind, file.Id, file.Name, file.CurrentVersion, f.WorkOrderId,
            db.WorkOrders.Where(w => w.Id == f.WorkOrderId).Select(w => w.Number).FirstOrDefault(),
            f.Reference, f.Status, f.TemplateVersion, f.CopiedFromId, f.CreatedAt, f.CreatedByName, f.UpdatedAt, f.UpdatedByName,
            f.SubmittedAt, f.SubmittedByName, f.SignedOffAt, f.SignedOffByName, f.LockedAt, f.LockedByName);

    private static async Task<List<object>> RowsAsync(TorqdDb db, List<FormTemplate> list)
    {
        var fileIds = list.Select(t => t.FileId).ToList();
        var ids = list.Select(t => t.Id).ToList();
        var files = await db.Files.AsNoTracking().Where(f => fileIds.Contains(f.Id)).ToDictionaryAsync(f => f.Id);
        var counts = await db.FilledForms.Where(f => ids.Contains(f.TemplateId)).GroupBy(f => f.TemplateId).Select(g => new { g.Key, n = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.n);
        var lines = (await db.FormAssignments.AsNoTracking().Where(a => ids.Contains(a.TemplateId))
            .Join(db.ProductLines, a => a.ProductLineId, l => l.Id, (a, l) => new { a.TemplateId, l.Name }).ToListAsync()).ToLookup(x => x.TemplateId, x => x.Name);
        return list.Select(t =>
        {
            var f = files[t.FileId];
            return (object)new
            {
                t.Id, t.Title, t.Kind, t.Category, t.IsRetired, t.SortOrder, t.CreatedAt, t.CreatedByName, t.UpdatedAt, t.UpdatedByName,
                fileId = f.Id, fileName = f.Name, extension = FileNames.Extension(f.Name), version = f.CurrentVersion, size = f.Size,
                filledCount = counts.TryGetValue(t.Id, out var n) ? n : 0, lines = lines[t.Id].OrderBy(x => x).ToList(),
            };
        }).ToList();
    }

    private static async Task<(FormTemplate?, string?)> CreateAsync(TorqdDb db, FileService files, FormSave save, string fileName, Stream content, Actor me, CancellationToken ct)
    {
        var t = new FormTemplate
        {
            Title = save.Title.Trim(), TitleKey = save.Title.Trim().ToLowerInvariant(), Kind = save.Kind, Category = Clean(save.Category), Description = Clean(save.Description),
            SortOrder = (await db.FormTemplates.MaxAsync(x => (int?)x.SortOrder, ct) ?? 0) + 1, CreatedByName = me.Name, UpdatedByName = me.Name,
        };
        var r = await files.AddOwnedAsync(FileScope.Form, t.Id, null, fileName, content, me, "Blank form", ct);
        if (r.File is null) return (null, r.Message ?? "Couldn't save the file.");
        t.FileId = r.File.Id;
        db.FormTemplates.Add(t);
        await db.SaveChangesAsync(ct);
        return (t, null);
    }

    private static async Task<IResult> ServeAsync(TorqdDb db, IFileStore store, HttpResponse response, Guid fileId, int? v, bool inline, CancellationToken ct)
    {
        var f = await db.Files.AsNoTracking().FirstAsync(x => x.Id == fileId, ct);
        var n = v ?? f.CurrentVersion;
        var ver = await db.FileVersions.AsNoTracking().FirstOrDefaultAsync(x => x.FileId == fileId && x.Number == n, ct);
        if (ver is null) return Results.NotFound();
        return inline ? await FileServing.InlineAsync(f.Name, f.ContentType, ver.StorageKey, store, response, ct)
            : Results.File(await store.OpenReadAsync(ver.StorageKey, ct), f.ContentType, f.Name);
    }

    private static async Task<IResult> PreviewAsync(TorqdDb db, IFileStore store, Guid fileId, int? v, CancellationToken ct)
    {
        var f = await db.Files.AsNoTracking().FirstAsync(x => x.Id == fileId, ct);
        var n = v ?? f.CurrentVersion;
        var ver = await db.FileVersions.AsNoTracking().FirstOrDefaultAsync(x => x.FileId == fileId && x.Number == n, ct);
        return ver is null ? Results.NotFound() : await FileServing.PreviewAsync(f.Name, ver.StorageKey, ver.Size, store, ct);
    }

    private static async Task<IResult> Move(TorqdDb db, CurrentUser current, AuditTrail audit, Guid id, string[] from, string verb, Action<FilledForm, string?> change)
    {
        var f = await db.FilledForms.FirstOrDefaultAsync(x => x.Id == id);
        if (f is null) return Results.NotFound();
        if (f.LockedAt is not null) return Validate.Problem(RecordLock.Message, 409);
        if (!from.Contains(f.Status)) return Validate.Problem($"Can't do that while the form is {f.Status.ToLowerInvariant()}.", 409);
        var me = (await current.GetAsync())?.DisplayName;
        change(f, me);
        f.UpdatedAt = DateTime.UtcNow; f.UpdatedByName = me;
        await db.SaveChangesAsync();
        await audit.RecordAsync("edit", "filled-form", id.ToString(), $"{verb} a filled form");
        return Results.Ok(new { id, status = f.Status });
    }

    private static string? Check(FormSave r) =>
        Validate.Required(r.Title, "Title", 255)
        ?? (FormKind.All.Contains(r.Kind) ? null : "Pick what the form is for.")
        ?? ((r.Category?.Length ?? 0) > 120 ? "The category is too long." : null)
        ?? ((r.Description?.Length ?? 0) > 1000 ? "The description is too long." : null);

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
