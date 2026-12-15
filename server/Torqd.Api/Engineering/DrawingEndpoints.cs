using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Files;
using Torqd.Api.Services;
using Torqd.Api.Work;

namespace Torqd.Api.Engineering;

public record DrawingSave(string DrawingNumber, string? Title, Guid? ProductLineId, string? Vendor = null);
public record DrawingFromFile(Guid FileId, string DrawingNumber, string? Title, string? Vendor = null, Guid? ProductLineId = null, Guid? FolderId = null);
public record StatusSave(string Status, string? Note = null, bool SupersedeOlder = false);
public record MarkupSave(int Page, string Kind, JsonElement Geometry, string? Color, string? Text);
public record DrawingFolderSave(string Name, Guid? ParentId = null);
public record DrawingMove(List<Guid> DrawingIds, Guid? FolderId);
/// <summary>Delete all: a product line or a drawing folder, and the person must type the exact count shown in the preview.</summary>
public record DrawingDeleteAll(Guid? LineId, Guid? FolderId, bool Unfiled, string? Confirm);

public static class DrawingEndpoints
{
    static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>Releasing a revision can mark the earlier released ones Superseded, so only one is current.</summary>
    static async Task SupersedeOlderAsync(TorqdDb db, Guid drawingId, int seq, string? who, CancellationToken ct)
    {
        foreach (var old in await db.DrawingRevisions.Where(x => x.DrawingId == drawingId && x.Seq < seq && x.Status == RevisionStatus.Released).ToListAsync(ct))
        { old.Status = RevisionStatus.Superseded; old.StatusChangedAt = DateTime.UtcNow; old.StatusChangedByName = who; }
    }

    /// <summary>Stores a file exactly as uploaded under an internal key. The name is kept as given.</summary>
    public static async Task<(string Key, long Size)> StoreAsync(IFileStore store, IFormFile file, CancellationToken ct)
    {
        var key = StorageKeys.New();
        await using var s = file.OpenReadStream();
        await store.PutAsync(key, s, FileNames.ContentType(file.FileName), ct);
        return (key, file.Length);
    }

    public static void MapDrawings(this WebApplication app)
    {
        var g = app.MapGroup("/api/eng/drawings");

        g.MapGet("", async (Guid? lineId, Guid? folderId, bool? unfiled, string? q, TorqdDb db) =>
        {
            var ds = db.Drawings.AsNoTracking().AsQueryable();
            if (lineId is { } l) ds = ds.Where(d => d.ProductLineId == l);
            if (folderId is { } fo) ds = ds.Where(d => d.FolderId == fo);
            else if (unfiled == true) ds = ds.Where(d => d.FolderId == null);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{SystemEndpoints.EscapeLike(q.Trim())}%";
                ds = ds.Where(d => EF.Functions.ILike(d.DrawingNumber, like, "\\") || EF.Functions.ILike(d.Title ?? "", like, "\\"));
            }
            var rows = await ds.OrderBy(d => d.NumberKey).Select(d => new
            {
                d.Id, d.DrawingNumber, d.Title, d.Vendor, d.ProductLineId, d.FolderId, d.CheckedOutByName, d.UpdatedAt,
                lineName = db.ProductLines.Where(x => x.Id == d.ProductLineId).Select(x => x.Name).FirstOrDefault(),
                folderName = db.DrawingFolders.Where(x => x.Id == d.FolderId).Select(x => x.Name).FirstOrDefault(),
                revision = db.DrawingRevisions.Where(r => r.DrawingId == d.Id).OrderByDescending(r => r.Seq).Select(r => r.Revision).FirstOrDefault(),
                status = db.DrawingRevisions.Where(r => r.DrawingId == d.Id).OrderByDescending(r => r.Seq).Select(r => r.Status).FirstOrDefault(),
                fileName = db.DrawingRevisions.Where(r => r.DrawingId == d.Id).OrderByDescending(r => r.Seq).Select(r => r.FileName).FirstOrDefault(),
                parts = db.PartDrawingLinks.Count(k => k.DrawingId == d.Id),
            }).Take(3000).ToListAsync();
            var paths = await Torqd.Api.Work.WorkOrderEndpoints.DrawingFolderPathsAsync(db);
            return Results.Ok(rows.Select(d => new
            {
                d.Id, d.DrawingNumber, d.Title, d.Vendor, d.ProductLineId, d.FolderId, d.CheckedOutByName, d.UpdatedAt,
                d.lineName, d.folderName, d.revision, d.status, d.fileName, d.parts,
                source = DrawingMatch.Label(d.Vendor, d.FolderId is { } fid && paths.TryGetValue(fid, out var p) ? p : d.folderName, d.Title),
            }));
        }).RequireAny(Permissions.EngView);

        // Parts whose only linked drawings are marked OLD, with the current drawing that carries the same number when there is one.
        // Nothing is changed here. A person re-points a part with the existing link buttons.
        g.MapGet("/old-links", async (TorqdDb db) =>
        {
            var paths = await WorkOrderEndpoints.DrawingFolderPathsAsync(db);
            var drawings = await db.Drawings.AsNoTracking().Select(d => new { d.Id, d.DrawingNumber, d.NumberKey, d.Title, d.FolderId }).ToListAsync();
            var old = drawings.Where(d => DrawingMatch.IsOld(d.DrawingNumber, d.Title, d.FolderId is { } f && paths.TryGetValue(f, out var pp) ? pp : null)).ToDictionary(d => d.Id);
            if (old.Count == 0) return Results.Ok(Array.Empty<object>());
            var current = drawings.Where(d => !old.ContainsKey(d.Id)).ToLookup(d => DrawingKeys.Key(d.DrawingNumber));
            var links = await db.PartDrawingLinks.AsNoTracking().Select(k => new { k.PartId, k.DrawingId }).ToListAsync();
            var stuck = links.GroupBy(k => k.PartId).Where(g2 => g2.All(k => old.ContainsKey(k.DrawingId))).ToList();
            var partIds = stuck.Select(x => x.Key).ToList();
            var parts = await db.Parts.AsNoTracking().Where(p => partIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.PartNumber);
            var rows = stuck.Where(x => parts.ContainsKey(x.Key)).Select(x =>
            {
                var o = old[x.First().DrawingId];
                var match = current[DrawingKeys.Key(DrawingMatch.WithoutOld(o.DrawingNumber))].FirstOrDefault();
                return new
                {
                    partId = x.Key, partNumber = parts[x.Key], oldDrawingId = o.Id, oldNumber = o.DrawingNumber,
                    newDrawingId = match?.Id, newNumber = match?.DrawingNumber,
                };
            }).OrderBy(r => r.partNumber).ToList();
            return Results.Ok(rows);
        }).RequireAny(Permissions.EngView);

        g.MapGet("/{id:guid}", async (Guid id, TorqdDb db) =>
        {
            var d = await db.Drawings.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            var revisions = await db.DrawingRevisions.AsNoTracking().Where(r => r.DrawingId == id).OrderByDescending(r => r.Seq)
                .Select(r => new { r.Id, r.Seq, r.Revision, r.Status, r.FileName, r.ContentType, r.Size, r.Note, r.CreatedAt, r.CreatedByName, r.StatusChangedAt, r.StatusChangedByName,
                    markups = db.Markups.Count(m => m.RevisionId == r.Id) }).ToListAsync();
            var parts = await (from k in db.PartDrawingLinks.AsNoTracking().Where(k => k.DrawingId == id)
                               join p in db.Parts on k.PartId equals p.Id
                               join l in db.ProductLines on p.ProductLineId equals l.Id
                               orderby p.PartKey
                               select new { p.Id, p.PartNumber, p.Description, line = l.Name, k.LinkedAt, k.LinkedByName, k.Method }).ToListAsync();
            var lineName = d.ProductLineId is { } lid ? await db.ProductLines.Where(x => x.Id == lid).Select(x => x.Name).FirstOrDefaultAsync() : null;
            var folderName = d.FolderId is { } fid ? await db.DrawingFolders.Where(x => x.Id == fid).Select(x => x.Name).FirstOrDefaultAsync() : null;
            var paths = await Torqd.Api.Work.WorkOrderEndpoints.DrawingFolderPathsAsync(db);
            var folderPath = d.FolderId is { } fid2 && paths.TryGetValue(fid2, out var path) ? path : folderName;
            return Results.Ok(new
            {
                d.Id, d.DrawingNumber, d.Title, d.Vendor, d.SourceFileId, source = DrawingMatch.Label(d.Vendor, folderPath, d.Title),
                d.ProductLineId, lineName, d.FolderId, folderName, d.CheckedOutById, d.CheckedOutByName, d.CheckedOutAt,
                d.CreatedAt, d.CreatedByName, d.UpdatedAt, d.UpdatedByName, revisions, parts,
            });
        }).RequireAny(Permissions.EngView);

        // Import drawing files. Each row carries the drawing number and revision the person confirmed in the preview; nothing is read from the file itself.
        g.MapPost("/import", async (HttpRequest request, TorqdDb db, IFileStore store, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) return Validate.Problem("Send the drawings as a form upload.");
            var form = await request.ReadFormAsync(ct);
            var files = form.Files.GetFiles("files");
            if (files.Count == 0) return Validate.Problem("Choose at least one drawing file.");
            var status = form["status"].ToString();
            if (!RevisionStatus.All.Contains(status)) return Validate.Problem("Pick the status these drawings are in: Draft, Released or Superseded.");
            Guid? lineId = Guid.TryParse(form["lineId"], out var lid) ? lid : null;
            if (lineId is { } l0 && !await db.ProductLines.AnyAsync(l => l.Id == l0, ct)) return Validate.Problem("That product line doesn't exist.");
            // the drawing folder picked for this import; left out, the drawings are not in a folder
            Guid? folderId = Guid.TryParse(form["folderId"], out var fid0) ? fid0 : null;
            var folderName = folderId is { } f0 ? await db.DrawingFolders.Where(x => x.Id == f0).Select(x => x.Name).FirstOrDefaultAsync(ct) : null;
            if (folderId is not null && folderName is null) return Validate.Problem("That drawing folder doesn't exist. Pick another folder, or none.");
            var numbers = form["numbers"]; var revisions = form["revisions"];
            var me = (await current.GetAsync())?.DisplayName;
            var keys = (await db.Drawings.Select(d => d.NumberKey).ToListAsync(ct)).ToHashSet();
            var results = new List<object>();
            var added = 0;
            for (var i = 0; i < files.Count; i++)
            {
                var f = files[i];
                var number = (i < numbers.Count ? numbers[i] : "")?.Trim() ?? "";
                var rev = (i < revisions.Count ? revisions[i] : "")?.Trim() ?? "";
                var name = Path.GetFileName(f.FileName);
                if (number.Length == 0) { results.Add(new { fileName = name, number, outcome = "invalid", message = "Enter a drawing number." }); continue; }
                if (number.Length > 100 || rev.Length > 20) { results.Add(new { fileName = name, number, outcome = "invalid", message = "Drawing number or revision is too long." }); continue; }
                if (FileNames.Problem(name) is { } bad) { results.Add(new { fileName = name, number, outcome = "invalid", message = bad }); continue; }
                var key = DrawingKeys.Key(number);
                if (!keys.Add(key)) { results.Add(new { fileName = name, number, outcome = "conflict", message = "A drawing with that number already exists. Use Revise on that drawing to add a revision." }); continue; }
                var (sk, size) = await StoreAsync(store, f, ct);
                var d = new Drawing { DrawingNumber = number, NumberKey = key, ProductLineId = lineId, FolderId = folderId, CreatedByName = me, UpdatedByName = me };
                d.Revisions.Add(new DrawingRevision { Seq = 1, Revision = rev, Status = status, FileName = name, StorageKey = sk, ContentType = FileNames.ContentType(name), Size = size, CreatedByName = me, StatusChangedAt = DateTime.UtcNow, StatusChangedByName = me });
                db.Drawings.Add(d);
                await db.SaveChangesAsync(ct);
                added++;
                results.Add(new { fileName = name, number, outcome = "created", id = d.Id, message = (string?)null });
            }
            if (added > 0) await audit.RecordAsync("create", "drawing", "many", folderName is null ? $"Imported {added} drawings" : $"Imported {added} drawings into folder {folderName}");
            return Results.Ok(new { added, results });
        }).RequireAny(Permissions.DrawingsAdd).ImportsOn();

        // A drawing whose PDF already lives in files. The revision points at that file; the bytes are not copied.
        g.MapPost("/from-file", async (DrawingFromFile req, TorqdDb db, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            if (Validate.Required(req.DrawingNumber, "Drawing number", 100) is { } err) return Validate.Problem(err);
            if ((req.Title?.Trim().Length ?? 0) > 300) return Validate.Problem("Title is too long.");
            if ((req.Vendor?.Trim().Length ?? 0) > 40) return Validate.Problem("Source is too long.");
            var file = await db.Files.AsNoTracking().FirstOrDefaultAsync(f => f.Id == req.FileId, ct);
            if (file is null) return Validate.Problem("That file doesn't exist.");
            var ver = await db.FileVersions.AsNoTracking().FirstOrDefaultAsync(v => v.FileId == file.Id && v.Number == file.CurrentVersion, ct);
            if (ver is null || string.IsNullOrWhiteSpace(ver.StorageKey)) return Validate.Problem("That file has nothing to show.");
            if (req.ProductLineId is { } lineId && !await db.ProductLines.AnyAsync(l => l.Id == lineId, ct)) return Validate.Problem("That product line doesn't exist.");
            if (req.FolderId is { } folderId && !await db.DrawingFolders.AnyAsync(f => f.Id == folderId, ct)) return Validate.Problem("That drawing folder doesn't exist.");
            var me = (await current.GetAsync())?.DisplayName;
            var number = req.DrawingNumber.Trim();
            var d = new Drawing
            {
                DrawingNumber = number, NumberKey = DrawingKeys.Key(number), Title = Clean(req.Title), Vendor = Clean(req.Vendor),
                ProductLineId = req.ProductLineId, FolderId = req.FolderId, SourceFileId = file.Id, CreatedByName = me, UpdatedByName = me,
            };
            var rev = new DrawingRevision
            {
                Seq = 1, Revision = "", Status = RevisionStatus.Released, FileName = file.Name, StorageKey = "",
                ContentType = file.ContentType, Size = ver.Size, CreatedByName = me, StatusChangedAt = DateTime.UtcNow, StatusChangedByName = me,
            };
            d.Revisions.Add(rev);
            db.Drawings.Add(d);
            await db.SaveChangesAsync(ct);
            await audit.RecordAsync("create", "drawing", d.Id.ToString(), $"Added drawing {d.DrawingNumber} from file {file.Name}");
            return Results.Ok(new { id = d.Id, revisionId = rev.Id });
        }).RequireAny(Permissions.DrawingsAdd);

        g.MapPut("/{id:guid}", async (Guid id, DrawingSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var d = await db.Drawings.FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            if (Validate.Required(req.DrawingNumber, "Drawing number", 100) is { } err) return Validate.Problem(err);
            if ((req.Title?.Length ?? 0) > 300) return Validate.Problem("Title is too long.");
            if ((req.Vendor?.Trim().Length ?? 0) > 40) return Validate.Problem("Source is too long.");
            var me = await current.GetAsync();
            if (d.CheckedOutById is { } h && h != me!.Id) return Validate.Problem($"Checked out by {d.CheckedOutByName}.", 409);
            var key = DrawingKeys.Key(req.DrawingNumber);
            // Drawings imported from the folder tree can share a number (same file name in two folders). Saving one of those
            // without changing its number is fine; only a changed number that another drawing already has is refused.
            if (key != d.NumberKey && await db.Drawings.AnyAsync(x => x.NumberKey == key && x.Id != id)) return Validate.Problem("Another drawing already has that number.", 409);
            if (req.ProductLineId is { } l && !await db.ProductLines.AnyAsync(x => x.Id == l)) return Validate.Problem("That product line doesn't exist.");
            d.DrawingNumber = req.DrawingNumber.Trim(); d.NumberKey = key; d.Title = Clean(req.Title); d.Vendor = Clean(req.Vendor); d.ProductLineId = req.ProductLineId;
            d.UpdatedAt = DateTime.UtcNow; d.UpdatedByName = me?.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "drawing", id.ToString(), $"Edited drawing {d.DrawingNumber}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.DrawingsEdit);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, IFileStore store, AuditTrail audit, CancellationToken ct) =>
        {
            var d = await db.Drawings.Include(x => x.Revisions).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (d is null) return Results.NotFound();
            var keys = d.Revisions.Select(r => r.StorageKey).Where(k => !string.IsNullOrWhiteSpace(k)).Distinct().ToList();
            var shared = await db.FileVersions.Where(v => keys.Contains(v.StorageKey)).Select(v => v.StorageKey).ToListAsync(ct);
            db.Drawings.Remove(d);
            await db.SaveChangesAsync(ct);
            foreach (var k in keys.Where(k => !shared.Contains(k))) { try { await store.DeleteAsync(k, ct); } catch { /* the record is gone; a stray stored copy is harmless */ } }
            await audit.RecordAsync("delete", "drawing", id.ToString(), $"Deleted drawing {d.DrawingNumber}");
            return Results.NoContent();
        }).RequireAny(Permissions.DrawingsDelete);

        // ---------- Drawing folders and Move to folder (never touches numbers, revisions or files) ----------
        // Each folder's count includes drawings in that folder and in the folders inside it.
        g.MapGet("/folders", async (TorqdDb db) =>
        {
            var folders = await db.DrawingFolders.AsNoTracking().OrderBy(f => f.NameKey)
                .Select(f => new { f.Id, f.Name, f.ParentId }).ToListAsync();
            var direct = await db.Drawings.AsNoTracking().Where(d => d.FolderId != null)
                .GroupBy(d => d.FolderId!.Value).Select(x => new { Id = x.Key, N = x.Count() })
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
            return Results.Ok(folders.Select(f => new { f.Id, f.Name, f.ParentId, drawings = counts[f.Id] }).ToList());
        }).RequireAny(Permissions.EngView);

        g.MapPost("/folders", async (DrawingFolderSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            if (Validate.Required(req.Name, "Folder name", 200) is { } err) return Validate.Problem(err);
            var name = req.Name.Trim(); var key = name.ToLowerInvariant();
            if (req.ParentId is { } pid && !await db.DrawingFolders.AnyAsync(x => x.Id == pid)) return Validate.Problem("That folder doesn't exist.");
            if (await db.DrawingFolders.AnyAsync(f => f.ParentId == req.ParentId && f.NameKey == key)) return Validate.Problem("A drawing folder with that name already exists here.", 409);
            var f = new DrawingFolder { Name = name, NameKey = key, ParentId = req.ParentId, CreatedByName = (await current.GetAsync())?.DisplayName };
            db.DrawingFolders.Add(f);
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "drawing-folder", f.Id.ToString(), $"Added drawing folder {f.Name}");
            return Results.Ok(new { f.Id, f.Name });
        }).RequireAny(Permissions.DrawingsEdit);

        g.MapPut("/folders/{fid:guid}", async (Guid fid, DrawingFolderSave req, TorqdDb db, AuditTrail audit) =>
        {
            var f = await db.DrawingFolders.FirstOrDefaultAsync(x => x.Id == fid);
            if (f is null) return Results.NotFound();
            if (Validate.Required(req.Name, "Folder name", 200) is { } err) return Validate.Problem(err);
            var key = req.Name.Trim().ToLowerInvariant();
            if (await db.DrawingFolders.AnyAsync(x => x.ParentId == f.ParentId && x.NameKey == key && x.Id != fid)) return Validate.Problem("A drawing folder with that name already exists here.", 409);
            var was = f.Name; f.Name = req.Name.Trim(); f.NameKey = key;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "drawing-folder", fid.ToString(), $"Renamed drawing folder {was} to {f.Name}");
            return Results.Ok(new { f.Id, f.Name });
        }).RequireAny(Permissions.DrawingsEdit);

        g.MapDelete("/folders/{fid:guid}", async (Guid fid, TorqdDb db, AuditTrail audit) =>
        {
            var f = await db.DrawingFolders.FirstOrDefaultAsync(x => x.Id == fid);
            if (f is null) return Results.NotFound();
            if (await db.Drawings.AnyAsync(d => d.FolderId == fid)) return Validate.Problem("Move the drawings out of this folder first.", 409);
            if (await db.DrawingFolders.AnyAsync(x => x.ParentId == fid)) return Validate.Problem("Move or delete the folders inside this folder first.", 409);
            db.DrawingFolders.Remove(f);
            await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "drawing-folder", fid.ToString(), $"Deleted drawing folder {f.Name}");
            return Results.NoContent();
        }).RequireAny(Permissions.DrawingsEdit);

        g.MapPost("/move", async (DrawingMove req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var ids = (req.DrawingIds ?? []).Distinct().ToList();
            if (ids.Count == 0) return Validate.Problem("Pick at least one drawing.");
            string? folderName = null;
            if (req.FolderId is { } fo && (folderName = await db.DrawingFolders.Where(f => f.Id == fo).Select(f => f.Name).FirstOrDefaultAsync()) is null) return Validate.Problem("That folder doesn't exist.");
            var me = await current.GetAsync();
            var list = await db.Drawings.Where(d => ids.Contains(d.Id)).ToListAsync();
            if (list.Count != ids.Count) return Results.NotFound();
            if (list.FirstOrDefault(d => d.CheckedOutById is { } h && h != me!.Id) is { } held) return Validate.Problem($"{held.DrawingNumber} is checked out by {held.CheckedOutByName}.", 409);
            foreach (var d in list) { d.FolderId = req.FolderId; d.UpdatedAt = DateTime.UtcNow; d.UpdatedByName = me?.DisplayName; }
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "drawing", list.Count == 1 ? list[0].Id.ToString() : "many", $"Moved {list.Count} drawing(s) to {folderName ?? "no folder"}");
            return Results.Ok(new { moved = list.Count });
        }).RequireAny(Permissions.DrawingsEdit);

        // ---------- Delete all: preview first, then confirm with the exact count ----------
        IQueryable<Drawing> Scope(TorqdDb db, DrawingDeleteAll req) =>
            req.FolderId is { } fo ? db.Drawings.Where(d => d.FolderId == fo)
            : req.LineId is { } l ? db.Drawings.Where(d => d.ProductLineId == l)
            : db.Drawings.Where(d => false);

        g.MapPost("/delete-all/preview", async (DrawingDeleteAll req, TorqdDb db) =>
        {
            if (req.LineId is null && req.FolderId is null) return Validate.Problem("Pick a product line or a drawing folder.");
            var q = Scope(db, req);
            return Results.Ok(new
            {
                drawings = await q.CountAsync(), revisions = await db.DrawingRevisions.CountAsync(r => q.Any(d => d.Id == r.DrawingId)),
                partLinks = await db.PartDrawingLinks.CountAsync(k => q.Any(d => d.Id == k.DrawingId)),
                checkedOut = await q.CountAsync(d => d.CheckedOutById != null),
                workOrders = await db.WorkOrders.CountAsync(w => w.DrawingId != null && q.Any(d => d.Id == w.DrawingId)),
            });
        }).RequireAny(Permissions.DrawingsDeleteAll);

        g.MapPost("/delete-all", async (DrawingDeleteAll req, TorqdDb db, IFileStore store, AuditTrail audit, CancellationToken ct) =>
        {
            if (req.LineId is null && req.FolderId is null) return Validate.Problem("Pick a product line or a drawing folder.");
            var list = await Scope(db, req).Include(d => d.Revisions).ToListAsync(ct);
            if (list.Count == 0) return Validate.Problem("There are no drawings there.");
            if ((req.Confirm ?? "").Trim() != list.Count.ToString()) return Validate.Problem($"Type {list.Count} to confirm deleting {list.Count} drawings.");
            if (list.FirstOrDefault(d => d.CheckedOutById != null) is { } held) return Validate.Problem($"{held.DrawingNumber} is checked out by {held.CheckedOutByName}. Check it in first.", 409);
            var keys = list.SelectMany(d => d.Revisions.Select(r => r.StorageKey)).ToList();
            db.Drawings.RemoveRange(list);
            await db.SaveChangesAsync(ct);
            foreach (var k in keys) { try { await store.DeleteAsync(k, ct); } catch { /* the records are gone; a stray stored copy is harmless */ } }
            await audit.RecordAsync("delete", "drawing", "many", $"Deleted all {list.Count} drawings in the {(req.FolderId is not null ? "folder" : "product line")}");
            return Results.Ok(new { deleted = list.Count });
        }).RequireAny(Permissions.DrawingsDeleteAll);

        // Revise: the engineer uploads the file and types the revision. The system never works out a revision.
        g.MapPost("/{id:guid}/revisions", async (Guid id, HttpRequest request, TorqdDb db, IFileStore store, CurrentUser current, AuditTrail audit, DocumentApproval approvals, CancellationToken ct) =>
        {
            var d = await db.Drawings.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (d is null) return Results.NotFound();
            var me = (await current.GetAsync())!;
            if (d.CheckedOutById is { } h && h != me.Id) return Validate.Problem($"Checked out by {d.CheckedOutByName}.", 409);
            if (!request.HasFormContentType) return Validate.Problem("Send the file as a form upload.");
            var form = await request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file");
            if (file is null) return Validate.Problem("Choose the drawing file for this revision.");
            var rev = form["revision"].ToString().Trim();
            var status = form["status"].ToString();
            var note = form["note"].ToString().Trim();
            if (rev.Length == 0) return Validate.Problem("Enter the revision.");
            if (rev.Length > 20 || note.Length > 400) return Validate.Problem("Revision or note is too long.");
            if (!RevisionStatus.All.Contains(status)) return Validate.Problem("Pick a status.");
            var name = Path.GetFileName(file.FileName);
            if (FileNames.Problem(name) is { } bad) return Validate.Problem(bad);
            var seq = (await db.DrawingRevisions.Where(r => r.DrawingId == id).MaxAsync(r => (int?)r.Seq, ct) ?? 0) + 1;
            var (sk, size) = await StoreAsync(store, file, ct);
            if (status == RevisionStatus.Released && form["supersede"] == "true") await SupersedeOlderAsync(db, id, seq, me.DisplayName, ct);
            db.DrawingRevisions.Add(new DrawingRevision { DrawingId = id, Seq = seq, Revision = rev, Status = status, FileName = name, StorageKey = sk, ContentType = FileNames.ContentType(name), Size = size, Note = note.Length > 0 ? note : null, CreatedByName = me.DisplayName, StatusChangedAt = DateTime.UtcNow, StatusChangedByName = me.DisplayName });
            if (d.CheckedOutById == me.Id) { d.CheckedOutById = null; d.CheckedOutByName = null; d.CheckedOutAt = null; }
            d.UpdatedAt = DateTime.UtcNow; d.UpdatedByName = me.DisplayName;
            await db.SaveChangesAsync(ct);
            await audit.RecordAsync("edit", "drawing", id.ToString(), $"Added revision {rev} to drawing {d.DrawingNumber}");
            await approvals.NoteSubjectSavedAsync("drawings", "drawing", id, seq, new Actor(me.Id, me.DisplayName), ct);
            return Results.Ok(new { id });
        }).RequireAny(Permissions.DrawingsRevise);

        g.MapPut("/{id:guid}/revisions/{rid:guid}/status", async (Guid id, Guid rid, StatusSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var r = await db.DrawingRevisions.FirstOrDefaultAsync(x => x.Id == rid && x.DrawingId == id);
            if (r is null) return Results.NotFound();
            if (!RevisionStatus.All.Contains(req.Status)) return Validate.Problem("Pick Draft, Released or Superseded.");
            var who = (await current.GetAsync())?.DisplayName;
            if (req.Status == RevisionStatus.Released)
            {
                var note = (req.Note ?? "").Trim();
                if (note.Length > 400) return Validate.Problem("The note is too long.");
                if (note.Length > 0) r.Note = note;
                if (req.SupersedeOlder) await SupersedeOlderAsync(db, id, r.Seq, who, default);
            }
            r.Status = req.Status; r.StatusChangedAt = DateTime.UtcNow; r.StatusChangedByName = who;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "drawing", id.ToString(), $"Set revision {r.Revision} to {r.Status}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.DrawingsRevise);

        g.MapPost("/{id:guid}/checkout", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var d = await db.Drawings.FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            var me = (await current.GetAsync())!;
            if (d.CheckedOutById is not null && d.CheckedOutById != me.Id) return Validate.Problem($"Already checked out by {d.CheckedOutByName}.", 409);
            d.CheckedOutById = me.Id; d.CheckedOutByName = me.DisplayName; d.CheckedOutAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            await audit.RecordAsync("checkout", "drawing", id.ToString(), $"Checked out drawing {d.DrawingNumber}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.DrawingsEdit);

        g.MapPost("/{id:guid}/undo-checkout", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var d = await db.Drawings.FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            var me = (await current.GetAsync())!;
            if (d.CheckedOutById is null) return Results.Ok(new { id });
            if (d.CheckedOutById != me.Id && !await current.HasAsync(Permissions.DrawingsRevise)) return Validate.Problem("Only the person who checked it out, or someone allowed to revise drawings, can release it.", 403);
            d.CheckedOutById = null; d.CheckedOutByName = null; d.CheckedOutAt = null;
            await db.SaveChangesAsync();
            await audit.RecordAsync("checkin", "drawing", id.ToString(), $"Undid check-out of drawing {d.DrawingNumber}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.DrawingsEdit, Permissions.DrawingsRevise);

        g.MapGet("/revisions/{rid:guid}/file", async (Guid rid, bool? inline, TorqdDb db, IFileStore store, HttpResponse response, CancellationToken ct) =>
        {
            var r = await db.DrawingRevisions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == rid, ct);
            if (r is null) return Results.NotFound();
            var loc = await DrawingFiles.LocateAsync(db, r, ct);
            if (loc is null) return Results.NotFound();
            var s = await store.OpenReadAsync(loc.StorageKey, ct);
            if (inline == true && FileNames.Inline(loc.FileName))
            {
                response.Headers["Content-Security-Policy"] = "sandbox; default-src 'none'; img-src 'self' data:; style-src 'unsafe-inline'";
                return Results.File(s, loc.ContentType, enableRangeProcessing: true);
            }
            return Results.File(s, loc.ContentType, loc.FileName);
        }).RequireAny(Permissions.EngView);

        // ---------- Markups: a separate layer; the drawing file is never changed ----------
        g.MapGet("/revisions/{rid:guid}/markups", async (Guid rid, TorqdDb db) =>
            Results.Ok((await db.Markups.AsNoTracking().Where(m => m.RevisionId == rid).OrderBy(m => m.CreatedAt).ToListAsync())
                .Select(m => new { m.Id, m.Page, m.Kind, geometry = JsonDocument.Parse(m.Geometry).RootElement, m.Color, m.Text, m.CreatedAt, m.CreatedByName, m.CreatedById })))
            .RequireAny(Permissions.EngView);

        g.MapPost("/revisions/{rid:guid}/markups", async (Guid rid, MarkupSave req, TorqdDb db, CurrentUser current) =>
        {
            if (!await db.DrawingRevisions.AnyAsync(r => r.Id == rid)) return Results.NotFound();
            if (req.Kind is not ("pen" or "box" or "note")) return Validate.Problem("Unknown markup.");
            if (req.Page is < 1 or > 500 || (req.Text?.Length ?? 0) > 500) return Validate.Problem("That markup isn't valid.");
            if (req.Geometry.ValueKind != JsonValueKind.Array || req.Geometry.GetArrayLength() > 4000) return Validate.Problem("That markup isn't valid.");
            foreach (var v in req.Geometry.EnumerateArray())
                if (v.ValueKind != JsonValueKind.Number || v.GetDouble() is < 0 or > 1) return Validate.Problem("That markup isn't valid.");
            var color = req.Color is { Length: 7 } c && c[0] == '#' && c[1..].All(Uri.IsHexDigit) ? c : "#e0261b";
            var me = (await current.GetAsync())!;
            var m = new Markup { RevisionId = rid, Page = req.Page, Kind = req.Kind, Geometry = req.Geometry.GetRawText(), Color = color, Text = Clean(req.Text), CreatedById = me.Id, CreatedByName = me.DisplayName };
            db.Markups.Add(m);
            await db.SaveChangesAsync();
            return Results.Created($"/api/eng/drawings/markups/{m.Id}", new { id = m.Id });
        }).RequireAny(Permissions.DrawingsEdit);

        g.MapDelete("/markups/{mid:guid}", async (Guid mid, TorqdDb db) =>
        {
            var m = await db.Markups.FirstOrDefaultAsync(x => x.Id == mid);
            if (m is null) return Results.NotFound();
            db.Markups.Remove(m);
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAny(Permissions.DrawingsEdit);

        // ---------- Revision history: product lines, then each line's drawings and their revision trail ----------
        g.MapGet("/history", async (TorqdDb db) =>
        {
            var lines = await db.ProductLines.AsNoTracking().OrderBy(l => l.SortOrder).ThenBy(l => l.NameKey).Select(l => new { l.Id, l.Name }).ToListAsync();
            var drawings = await db.Drawings.AsNoTracking().OrderBy(d => d.NumberKey).Select(d => new { d.Id, d.DrawingNumber, d.Title, d.ProductLineId }).ToListAsync();
            var revs = (await db.DrawingRevisions.AsNoTracking().OrderByDescending(r => r.Seq)
                .Select(r => new { r.DrawingId, r.Id, r.Revision, r.Status, r.FileName, r.CreatedAt, r.CreatedByName, r.StatusChangedAt, r.StatusChangedByName, r.Note }).ToListAsync())
                .GroupBy(r => r.DrawingId).ToDictionary(x => x.Key, x => x.ToList());
            object Group(Guid? lineId, string name) => new
            {
                id = lineId, name,
                drawings = drawings.Where(d => d.ProductLineId == lineId).Select(d => new { d.Id, d.DrawingNumber, d.Title, revisions = revs.GetValueOrDefault(d.Id) ?? [] }),
            };
            var groups = lines.Select(l => Group(l.Id, l.Name)).ToList();
            if (drawings.Any(d => d.ProductLineId is null)) groups.Add(Group(null, "No product line"));
            return Results.Ok(groups);
        }).RequireAny(Permissions.EngView);
    }
}
