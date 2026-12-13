using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Files;
using Torqd.Api.Services;

namespace Torqd.Api.Engineering;

public record WiSave(string Number, string Title, Guid? ProductLineId, string? InstructionType = null, string? DocumentType = null);
public record WiReject(string Reason);
public record WiFolderSave(string Name, Guid? ParentId = null);
/// <summary>Move work instructions into a folder, or back to no folder. Numbers, titles, statuses, revisions and files stay as they are.</summary>
public record WiMove(List<Guid> WorkInstructionIds, Guid? FolderId);
/// <summary>Electronic signature on approval: the approver's password, their name typed as their signature, and what it means.</summary>
public record WiApprove(string? Password, string? Signature, string? Meaning);

/// <summary>Work instructions saved as files: the company's own number, revisions it types, and a simple review: submit, approve (signed) or reject.</summary>
public static class WorkInstructionEndpoints
{
    public static void MapWorkInstructions(this WebApplication app)
    {
        var g = app.MapGroup("/api/eng/wi");

        g.MapGet("", async (Guid? lineId, string? status, string? q, Guid? folderId, bool? unfiled, TorqdDb db) =>
        {
            var w = db.WorkInstructions.AsNoTracking().AsQueryable();
            if (lineId is { } l) w = w.Where(x => x.ProductLineId == l);
            // No folder argument keeps the old list (every matching work instruction). The page asks for unfiled at the top, or one folder when it is open.
            if (folderId is { } fo) w = w.Where(x => x.FolderId == fo);
            else if (unfiled == true) w = w.Where(x => x.FolderId == null);
            if (!string.IsNullOrWhiteSpace(status)) w = w.Where(x => x.Status == status);
            else w = w.Where(x => x.Status != WiStatus.Archived);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{SystemEndpoints.EscapeLike(q.Trim())}%";
                w = w.Where(x => EF.Functions.ILike(x.Number, like, "\\") || EF.Functions.ILike(x.Title, like, "\\"));
            }
            return Results.Ok(await w.OrderBy(x => x.NumberKey).Select(x => new
            {
                x.Id, x.Number, x.Title, x.ProductLineId, x.InstructionType, x.DocumentType, x.Status, x.UpdatedAt, x.ApprovedByName, x.ApprovedAt, x.FolderId,
                lineName = db.ProductLines.Where(p => p.Id == x.ProductLineId).Select(p => p.Name).FirstOrDefault(),
                revision = db.WorkInstructionRevisions.Where(r => r.WorkInstructionId == x.Id).OrderByDescending(r => r.Seq).Select(r => r.Revision).FirstOrDefault(),
                fileName = db.WorkInstructionRevisions.Where(r => r.WorkInstructionId == x.Id).OrderByDescending(r => r.Seq).Select(r => r.FileName).FirstOrDefault(),
            }).Take(3000).ToListAsync());
        }).RequireAny(Permissions.EngView);

        g.MapGet("/{id:guid}", async (Guid id, TorqdDb db) =>
        {
            var w = await db.WorkInstructions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (w is null) return Results.NotFound();
            var revisions = await db.WorkInstructionRevisions.AsNoTracking().Where(r => r.WorkInstructionId == id).OrderByDescending(r => r.Seq)
                .Select(r => new { r.Id, r.Seq, r.Revision, r.FileName, r.ContentType, r.Size, r.Note, r.CreatedAt, r.CreatedByName }).ToListAsync();
            var lineName = w.ProductLineId is { } lid ? await db.ProductLines.Where(x => x.Id == lid).Select(x => x.Name).FirstOrDefaultAsync() : null;
            return Results.Ok(new
            {
                w.Id, w.Number, w.Title, w.ProductLineId, w.InstructionType, w.DocumentType, lineName, w.Status, w.ApprovedByName, w.ApprovedAt, w.ApprovalSignature, w.ApprovalMeaning, w.ApprovedRevision, w.RejectedByName, w.RejectReason,
                w.CreatedAt, w.CreatedByName, w.UpdatedAt, w.UpdatedByName, revisions,
            });
        }).RequireAny(Permissions.EngView);

        g.MapPost("", async (HttpRequest request, TorqdDb db, IFileStore store, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) return Validate.Problem("Send the work instruction as a form upload.");
            var form = await request.ReadFormAsync(ct);
            var number = form["number"].ToString().Trim(); var title = form["title"].ToString().Trim(); var rev = form["revision"].ToString().Trim();
            if ((Validate.Required(number, "Number", 100) ?? Validate.Required(title, "Title", 300) ?? Validate.Required(rev, "Revision", 20)) is { } err) return Validate.Problem(err);
            var file = form.Files.GetFile("file");
            if (file is null) return Validate.Problem("Choose the work instruction file.");
            var name = Path.GetFileName(file.FileName);
            if (FileNames.Problem(name) is { } bad) return Validate.Problem(bad);
            Guid? lineId = Guid.TryParse(form["lineId"], out var lid) ? lid : null;
            if (lineId is { } l0 && !await db.ProductLines.AnyAsync(l => l.Id == l0, ct)) return Validate.Problem("That product line doesn't exist.");
            Guid? folderId = Guid.TryParse(form["folderId"], out var fid) ? fid : null;
            if (folderId is { } f0 && !await db.WorkInstructionFolders.AnyAsync(f => f.Id == f0, ct)) return Validate.Problem("That folder doesn't exist.");
            var key = number.ToLowerInvariant();
            if (await db.WorkInstructions.AnyAsync(x => x.NumberKey == key, ct)) return Validate.Problem("A work instruction with that number already exists.", 409);
            var me = (await current.GetAsync())?.DisplayName;
            var (sk, size) = await DrawingEndpoints.StoreAsync(store, file, ct);
            var w = new WorkInstruction { Number = number, NumberKey = key, Title = title, ProductLineId = lineId, FolderId = folderId, CreatedByName = me, UpdatedByName = me };
            w.Revisions.Add(new WorkInstructionRevision { Seq = 1, Revision = rev, FileName = name, StorageKey = sk, ContentType = FileNames.ContentType(name), Size = size, CreatedByName = me, Note = NoteOf(form) });
            db.WorkInstructions.Add(w);
            await db.SaveChangesAsync(ct);
            await audit.RecordAsync("create", "work-instruction", w.Id.ToString(), $"Added work instruction {w.Number}");
            return Results.Created($"/api/eng/wi/{w.Id}", new { id = w.Id });
        }).RequireAny(Permissions.WiEdit);

        g.MapPut("/{id:guid}", async (Guid id, WiSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var w = await db.WorkInstructions.FirstOrDefaultAsync(x => x.Id == id);
            if (w is null) return Results.NotFound();
            if ((Validate.Required(req.Number, "Number", 100) ?? Validate.Required(req.Title, "Title", 300)) is { } err) return Validate.Problem(err);
            var key = req.Number.Trim().ToLowerInvariant();
            if (await db.WorkInstructions.AnyAsync(x => x.NumberKey == key && x.Id != id)) return Validate.Problem("Another work instruction already has that number.", 409);
            if (req.ProductLineId is { } l && !await db.ProductLines.AnyAsync(x => x.Id == l)) return Validate.Problem("That product line doesn't exist.");
            if ((req.InstructionType?.Trim().Length ?? 0) > 120 || (req.DocumentType?.Trim().Length ?? 0) > 120) return Validate.Problem("Keep the type to 120 characters.");
            w.Number = req.Number.Trim(); w.NumberKey = key; w.Title = req.Title.Trim(); w.ProductLineId = req.ProductLineId;
            w.InstructionType = string.IsNullOrWhiteSpace(req.InstructionType) ? null : req.InstructionType.Trim();
            w.DocumentType = string.IsNullOrWhiteSpace(req.DocumentType) ? null : req.DocumentType.Trim();
            w.UpdatedAt = DateTime.UtcNow; w.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "work-instruction", id.ToString(), $"Edited work instruction {w.Number}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.WiEdit);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, IFileStore store, AuditTrail audit, CancellationToken ct) =>
        {
            var w = await db.WorkInstructions.Include(x => x.Revisions).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (w is null) return Results.NotFound();
            var keys = w.Revisions.Select(r => r.StorageKey).ToList();
            db.WorkInstructions.Remove(w);
            await db.SaveChangesAsync(ct);
            foreach (var k in keys) { try { await store.DeleteAsync(k, ct); } catch { } }
            await audit.RecordAsync("delete", "work-instruction", id.ToString(), $"Deleted work instruction {w.Number}");
            return Results.NoContent();
        }).RequireAny(Permissions.WiDelete);

        // A new revision goes back to Draft until it is approved again.
        g.MapPost("/{id:guid}/revisions", async (Guid id, HttpRequest request, TorqdDb db, IFileStore store, CurrentUser current, AuditTrail audit, DocumentApproval approvals, CancellationToken ct) =>
        {
            var w = await db.WorkInstructions.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (w is null) return Results.NotFound();
            if (w.Status == WiStatus.Archived) return Validate.Problem("Restore it before revising.", 409);
            if (!request.HasFormContentType) return Validate.Problem("Send the file as a form upload.");
            var form = await request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file");
            var rev = form["revision"].ToString().Trim();
            if (file is null) return Validate.Problem("Choose the file for this revision.");
            if (Validate.Required(rev, "Revision", 20) is { } err) return Validate.Problem(err);
            var name = Path.GetFileName(file.FileName);
            if (FileNames.Problem(name) is { } bad) return Validate.Problem(bad);
            var seq = (await db.WorkInstructionRevisions.Where(r => r.WorkInstructionId == id).MaxAsync(r => (int?)r.Seq, ct) ?? 0) + 1;
            var user = await current.GetAsync();
            var me = user?.DisplayName;
            var (sk, size) = await DrawingEndpoints.StoreAsync(store, file, ct);
            db.WorkInstructionRevisions.Add(new WorkInstructionRevision { WorkInstructionId = id, Seq = seq, Revision = rev, FileName = name, StorageKey = sk, ContentType = FileNames.ContentType(name), Size = size, CreatedByName = me, Note = NoteOf(form) });
            w.Status = WiStatus.Draft; w.ApprovedByName = null; w.ApprovedAt = null; w.ApprovalSignature = null; w.ApprovalMeaning = null; w.ApprovedRevision = null; w.RejectedByName = null; w.RejectReason = null;
            w.UpdatedAt = DateTime.UtcNow; w.UpdatedByName = me;
            await db.SaveChangesAsync(ct);
            await audit.RecordAsync("edit", "work-instruction", id.ToString(), $"Revised work instruction {w.Number} to {rev}");
            await approvals.NoteSubjectSavedAsync("work-instructions", "wi", id, seq, new Actor(user?.Id, me), ct);
            return Results.Ok(new { id });
        }).RequireAny(Permissions.WiEdit);

        g.MapPost("/{id:guid}/submit", (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
            Move(id, db, current, audit, [WiStatus.Draft], WiStatus.InReview, "Submitted", w => { w.RejectedByName = null; w.RejectReason = null; })).RequireAny(Permissions.WiEdit);

        g.MapPost("/{id:guid}/approve", async (Guid id, WiApprove req, TorqdDb db, CurrentUser current, AuditTrail audit, IPasswordHasher<User> hasher) =>
        {
            var me = (await current.GetAsync())!;
            if (string.IsNullOrEmpty(req.Password) || hasher.VerifyHashedPassword(me, me.PasswordHash, req.Password) == PasswordVerificationResult.Failed)
                return Validate.Problem("Enter your own password to sign.", 401);
            var typed = (req.Signature ?? "").Trim();
            if (!string.Equals(typed, me.DisplayName.Trim(), StringComparison.OrdinalIgnoreCase))
                return Validate.Problem($"Type your name exactly as it is in TORQ'D ({me.DisplayName}) to sign.");
            var more = await MoreSettings.ReadAsync(db);
            var existing = await db.WorkInstructions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (existing is null) return Results.NotFound();
            if (MoreSettings.On(more, "preventSelfApproval")
                && (SameName(me.DisplayName, existing.CreatedByName) || SameName(me.DisplayName, existing.UpdatedByName)))
                return Validate.Problem("You can't approve a work instruction you wrote or submitted.");
            var statement = MoreSettings.Text(more, "approvalStatement", "Approved for release");
            var meaning = string.IsNullOrWhiteSpace(req.Meaning) ? statement : req.Meaning.Trim();
            if (meaning.Length > 200) return Validate.Problem("The meaning is too long.");
            var rev = await db.WorkInstructionRevisions.Where(r => r.WorkInstructionId == id).OrderByDescending(r => r.Seq).Select(r => r.Revision).FirstOrDefaultAsync();
            return await Move(id, db, current, audit, [WiStatus.InReview], WiStatus.Released, $"Approved and signed ({meaning})", w =>
            {
                w.ApprovedByName = me.DisplayName; w.ApprovedAt = DateTime.UtcNow; w.ApprovalSignature = typed; w.ApprovalMeaning = meaning; w.ApprovedRevision = rev;
            });
        }).RequireAny(Permissions.WiApprove);

        g.MapPost("/{id:guid}/reject", async (Guid id, WiReject req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            if (Validate.Required(req.Reason, "Reason", 500) is { } err) return Validate.Problem(err);
            var me = (await current.GetAsync())!;
            return await Move(id, db, current, audit, [WiStatus.InReview], WiStatus.Draft, "Rejected", w => { w.RejectedByName = me.DisplayName; w.RejectReason = req.Reason.Trim(); });
        }).RequireAny(Permissions.WiApprove);

        g.MapPost("/{id:guid}/archive", (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
            Move(id, db, current, audit, [WiStatus.Draft, WiStatus.InReview, WiStatus.Released], WiStatus.Archived, "Archived", w => w.StatusBeforeArchive = w.Status)).RequireAny(Permissions.WiEdit);

        g.MapPost("/{id:guid}/restore", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var w = await db.WorkInstructions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (w is null) return Results.NotFound();
            return await Move(id, db, current, audit, [WiStatus.Archived], w.StatusBeforeArchive ?? WiStatus.Draft, "Restored", x => x.StatusBeforeArchive = null);
        }).RequireAny(Permissions.WiEdit);

        g.MapGet("/revisions/{rid:guid}/file", async (Guid rid, bool? inline, TorqdDb db, IFileStore store, HttpResponse response, CancellationToken ct) =>
        {
            var r = await db.WorkInstructionRevisions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == rid, ct);
            if (r is null) return Results.NotFound();
            var s = await store.OpenReadAsync(r.StorageKey, ct);
            if (inline == true && FileNames.Inline(r.FileName))
            {
                response.Headers["Content-Security-Policy"] = "sandbox; default-src 'none'; img-src 'self' data:; style-src 'unsafe-inline'";
                return Results.File(s, r.ContentType, enableRangeProcessing: true);
            }
            return Results.File(s, r.ContentType, r.FileName);
        }).RequireAny(Permissions.EngView);

        // ---------- Folders. Creating or moving one never changes a work instruction's number, title, status, revision or file. ----------
        // Each folder's count includes work instructions in that folder and in the folders inside it.
        g.MapGet("/folders", async (TorqdDb db) =>
        {
            var folders = await db.WorkInstructionFolders.AsNoTracking().OrderBy(f => f.NameKey)
                .Select(f => new { f.Id, f.Name, f.ParentId }).ToListAsync();
            var direct = await db.WorkInstructions.AsNoTracking().Where(w => w.FolderId != null)
                .GroupBy(w => w.FolderId!.Value).Select(x => new { Id = x.Key, N = x.Count() })
                .ToDictionaryAsync(x => x.Id, x => x.N);
            var byId = folders.ToDictionary(f => f.Id);
            var counts = folders.ToDictionary(f => f.Id, f => direct.GetValueOrDefault(f.Id));
            foreach (var f in folders)
            {
                var n = direct.GetValueOrDefault(f.Id);
                var parent = f.ParentId;
                var seen = new HashSet<Guid> { f.Id };
                while (parent is { } pid && seen.Add(pid) && byId.ContainsKey(pid))
                {
                    counts[pid] += n;
                    parent = byId[pid].ParentId;
                }
            }
            return Results.Ok(folders.Select(f => new { f.Id, f.Name, f.ParentId, workInstructions = counts[f.Id] }).ToList());
        }).RequireAny(Permissions.EngView);

        g.MapPost("/folders", async (WiFolderSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            if (Validate.Required(req.Name, "Folder name", 200) is { } err) return Validate.Problem(err);
            var name = req.Name.Trim(); var key = name.ToLowerInvariant();
            if (req.ParentId is { } pid && !await db.WorkInstructionFolders.AnyAsync(x => x.Id == pid)) return Validate.Problem("That folder doesn't exist.");
            if (await db.WorkInstructionFolders.AnyAsync(f => f.ParentId == req.ParentId && f.NameKey == key)) return Validate.Problem("A work instruction folder with that name already exists here.", 409);
            var f = new WorkInstructionFolder { Name = name, NameKey = key, ParentId = req.ParentId, CreatedByName = (await current.GetAsync())?.DisplayName };
            db.WorkInstructionFolders.Add(f);
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "work-instruction-folder", f.Id.ToString(), $"Added work instruction folder {f.Name}");
            return Results.Ok(new { f.Id, f.Name });
        }).RequireAny(Permissions.WiEdit);

        g.MapPut("/folders/{fid:guid}", async (Guid fid, WiFolderSave req, TorqdDb db, AuditTrail audit) =>
        {
            var f = await db.WorkInstructionFolders.FirstOrDefaultAsync(x => x.Id == fid);
            if (f is null) return Results.NotFound();
            if (Validate.Required(req.Name, "Folder name", 200) is { } err) return Validate.Problem(err);
            var key = req.Name.Trim().ToLowerInvariant();
            if (await db.WorkInstructionFolders.AnyAsync(x => x.ParentId == f.ParentId && x.NameKey == key && x.Id != fid)) return Validate.Problem("A work instruction folder with that name already exists here.", 409);
            var was = f.Name; f.Name = req.Name.Trim(); f.NameKey = key;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "work-instruction-folder", fid.ToString(), $"Renamed work instruction folder {was} to {f.Name}");
            return Results.Ok(new { f.Id, f.Name });
        }).RequireAny(Permissions.WiEdit);

        g.MapDelete("/folders/{fid:guid}", async (Guid fid, TorqdDb db, AuditTrail audit) =>
        {
            var f = await db.WorkInstructionFolders.FirstOrDefaultAsync(x => x.Id == fid);
            if (f is null) return Results.NotFound();
            if (await db.WorkInstructions.AnyAsync(w => w.FolderId == fid)) return Validate.Problem("Move the work instructions out of this folder first.", 409);
            if (await db.WorkInstructionFolders.AnyAsync(x => x.ParentId == fid)) return Validate.Problem("Move or delete the folders inside this folder first.", 409);
            db.WorkInstructionFolders.Remove(f);
            await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "work-instruction-folder", fid.ToString(), $"Deleted work instruction folder {f.Name}");
            return Results.NoContent();
        }).RequireAny(Permissions.WiEdit);

        g.MapPost("/move", async (WiMove req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var ids = (req.WorkInstructionIds ?? []).Distinct().ToList();
            if (ids.Count == 0) return Validate.Problem("Pick at least one work instruction.");
            string? folderName = null;
            if (req.FolderId is { } fo && (folderName = await db.WorkInstructionFolders.Where(f => f.Id == fo).Select(f => f.Name).FirstOrDefaultAsync()) is null) return Validate.Problem("That folder doesn't exist.");
            var me = await current.GetAsync();
            var list = await db.WorkInstructions.Where(w => ids.Contains(w.Id)).ToListAsync();
            if (list.Count != ids.Count) return Results.NotFound();
            foreach (var w in list) { w.FolderId = req.FolderId; w.UpdatedAt = DateTime.UtcNow; w.UpdatedByName = me?.DisplayName; }
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "work-instruction", list.Count == 1 ? list[0].Id.ToString() : "many", $"Moved {list.Count} work instruction(s) to {folderName ?? "no folder"}");
            return Results.Ok(new { moved = list.Count });
        }).RequireAny(Permissions.WiEdit);
    }

    static bool SameName(string? a, string? b) => !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    static string? NoteOf(IFormCollection form)
    {
        var n = form["note"].ToString().Trim();
        return n.Length == 0 ? null : n.Length > 400 ? n[..400] : n;
    }

    static async Task<IResult> Move(Guid id, TorqdDb db, CurrentUser current, AuditTrail audit, string[] from, string to, string verb, Action<WorkInstruction> also)
    {
        var w = await db.WorkInstructions.FirstOrDefaultAsync(x => x.Id == id);
        if (w is null) return Results.NotFound();
        if (!from.Contains(w.Status)) return Validate.Problem($"A work instruction that is {w.Status} can't be {verb.ToLowerInvariant()}.", 409);
        also(w);
        w.Status = to; w.UpdatedAt = DateTime.UtcNow; w.UpdatedByName = (await current.GetAsync())?.DisplayName;
        await db.SaveChangesAsync();
        await audit.RecordAsync("edit", "work-instruction", id.ToString(), $"{verb} work instruction {w.Number}");
        return Results.Ok(new { id, status = w.Status });
    }
}
