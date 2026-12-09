using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Engineering;
using Torqd.Api.Files;
using Torqd.Api.Services;

namespace Torqd.Api.Work;

public record PacketSave(string PartNumber, string? Description, Guid? ProductLineId);
public record NoteSave(string Text);
public record PacketLinkSave(string Kind, Guid TargetId, string? Label);
public record DrawingMetaSave(string? DrawingNumber, string? Title, string? Revision);
public record ReleaseSave(string Choice, bool AddPart, bool AddDrawings);

/// <summary>
/// Development packets. Everyone signed in can see and work them. There is no sign-off.
/// Unreleased drawings stay on the packet and out of the Drawings list until a release explicitly adds them.
/// </summary>
public static class DevelopmentEndpoints
{
    public const string DrawingScope = "dev-drawing";
    public const string TestScope = "dev-test";
    static readonly string[] DrawingExt = [".pdf", ".png", ".jpg", ".jpeg", ".tif", ".tiff", ".dwg", ".dxf", ".webp"];

    public static void MapDevelopment(this WebApplication app)
    {
        var g = app.MapGroup("/api/development");

        g.MapGet("", async (TorqdDb db) =>
        {
            var rows = await db.DevelopmentPackets.AsNoTracking().OrderBy(p => p.CreatedAt).ToListAsync();
            var lines = await db.ProductLines.AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.Name);
            return Results.Ok(rows.Select(p => new
            {
                p.Id, p.PartNumber, p.Description, p.ProductLineId, lineName = p.ProductLineId is { } l && lines.TryGetValue(l, out var n) ? n : null,
                p.Status, p.ReleaseChoice, p.ReleasedAt, p.ReleasedByName, p.CreatedAt, p.CreatedByName,
            }));
        }).RequireAny();

        g.MapGet("/{id:guid}", async (Guid id, TorqdDb db) =>
            await db.DevelopmentPackets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id) is { } p ? Results.Ok(await DetailAsync(db, p)) : Results.NotFound()).RequireAny();

        g.MapPost("", async (PacketSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var me = (await current.GetAsync())!;
            var p = new DevelopmentPacket { CreatedById = me.Id, CreatedByName = me.DisplayName, UpdatedByName = me.DisplayName };
            if (await ApplyAsync(db, p, req) is { } err) return Validate.Problem(err);
            db.DevelopmentPackets.Add(p);
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "development", p.Id.ToString(), $"Started a development packet for {p.PartNumber}");
            return Results.Created($"/api/development/{p.Id}", new { id = p.Id });
        }).RequireAny();

        g.MapPut("/{id:guid}", async (Guid id, PacketSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var p = await db.DevelopmentPackets.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (p.Status != "Open") return Validate.Problem("This packet is released. Its part number stays as it was.", 409);
            if (await ApplyAsync(db, p, req) is { } err) return Validate.Problem(err);
            p.UpdatedAt = DateTime.UtcNow; p.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "development", id.ToString(), $"Edited development packet {p.PartNumber}");
            return Results.Ok(new { id });
        }).RequireAny();

        g.MapPost("/{id:guid}/notes", async (Guid id, NoteSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var p = await db.DevelopmentPackets.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            var text = (req.Text ?? "").Trim();
            if (text.Length == 0) return Validate.Problem("Write the note.");
            if (text.Length > 4000) return Validate.Problem("Keep the note to 4000 characters.");
            var me = (await current.GetAsync())!;
            var note = new DevelopmentNote { PacketId = id, Text = text, AuthorId = me.Id, AuthorName = me.DisplayName };
            db.DevelopmentNotes.Add(note);
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "development-note", note.Id.ToString(), $"Note on {p.PartNumber}");
            return Results.Created($"/api/development/{id}", new { id = note.Id, note.CreatedAt, note.AuthorName });
        }).RequireAny();

        g.MapPost("/{id:guid}/links", async (Guid id, PacketLinkSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var p = await db.DevelopmentPackets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            var kind = (req.Kind ?? "").Trim().ToLowerInvariant();
            if (kind is not ("form" or "work-order")) return Validate.Problem("Link a development form or a work order.");
            if (kind == "form")
            {
                var form = await db.FilledForms.AsNoTracking().Where(f => f.Id == req.TargetId)
                    .Select(f => new { f.Id, kind = db.FormTemplates.Where(t => t.Id == f.TemplateId).Select(t => t.Kind).FirstOrDefault() }).FirstOrDefaultAsync();
                if (form is null) return Validate.Problem("That filled form doesn't exist.");
                if (form.kind != FormKind.Development) return Validate.Problem("Pick a development form. Its name and lock are left as they are.");
            }
            else if (!await db.WorkOrders.AnyAsync(w => w.Id == req.TargetId)) return Validate.Problem("That work order doesn't exist.");
            if (await db.DevelopmentLinks.AnyAsync(l => l.PacketId == id && l.Kind == kind && l.TargetId == req.TargetId))
                return Validate.Problem("That's already on this packet.", 409);
            var label = string.IsNullOrWhiteSpace(req.Label) ? null : req.Label.Trim();
            if (label?.Length > 80) return Validate.Problem("Keep the name to 80 characters.");
            var me = (await current.GetAsync())!;
            var link = new DevelopmentLink { PacketId = id, Kind = kind, TargetId = req.TargetId, Label = label, CreatedByName = me.DisplayName };
            db.DevelopmentLinks.Add(link);
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "development", id.ToString(), $"Linked a {kind} to {p.PartNumber}");
            return Results.Ok(new { id = link.Id });
        }).RequireAny();

        g.MapDelete("/{id:guid}/links/{linkId:guid}", async (Guid id, Guid linkId, TorqdDb db, AuditTrail audit) =>
        {
            var link = await db.DevelopmentLinks.FirstOrDefaultAsync(l => l.Id == linkId && l.PacketId == id);
            if (link is null) return Results.NotFound();
            db.DevelopmentLinks.Remove(link);
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "development", id.ToString(), "Removed a link from the development packet");
            return Results.NoContent();
        }).RequireAny();

        g.MapPost("/{id:guid}/drawings", async (Guid id, HttpRequest request, TorqdDb db, FileService files, CurrentUser current, CancellationToken ct) =>
        {
            if (!await db.DevelopmentPackets.AnyAsync(p => p.Id == id, ct)) return Results.NotFound();
            if (!request.HasFormContentType) return Validate.Problem("Send the drawing as a form upload.");
            var form = await request.ReadFormAsync(ct);
            var file = form.Files.FirstOrDefault();
            if (file is null) return Validate.Problem("Choose the drawing file.");
            var name = Path.GetFileName(file.FileName);
            var ext = Path.GetExtension(name).ToLowerInvariant();
            if (!DrawingExt.Contains(ext)) return Validate.Problem("Drawings here are pdf, png, jpg, tif, dwg or dxf.");
            if (file.Length > 30L * 1024 * 1024) return Validate.Problem("A drawing file can be up to 30 MB.");
            var number = Blank(form["drawingNumber"].ToString());
            var title = Blank(form["title"].ToString());
            var revision = Blank(form["revision"].ToString());
            if (number?.Length > 100 || (revision?.Length ?? 0) > 20 || (title?.Length ?? 0) > 300) return Validate.Problem("The drawing number, title or revision is too long.");
            await using var s = file.OpenReadStream();
            var added = await files.AddOwnedAsync(DrawingScope, id, null, name, s, await FileEndpoints.ActorAsync(current), "Drawing kept on the development packet", ct);
            if (added.File is null || added.Outcome != "created") return Validate.Problem(added.Message ?? "Couldn't save the drawing.", added.Outcome == "conflict" ? 409 : 400);
            var row = new DevelopmentDrawing { PacketId = id, FileId = added.File.Id, DrawingNumber = number, Title = title, Revision = revision };
            db.DevelopmentDrawings.Add(row);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { id = row.Id, fileId = added.File.Id });
        }).RequireAny();

        g.MapPut("/{id:guid}/drawings/{drawingId:guid}", async (Guid id, Guid drawingId, DrawingMetaSave req, TorqdDb db, AuditTrail audit) =>
        {
            var row = await db.DevelopmentDrawings.FirstOrDefaultAsync(d => d.Id == drawingId && d.PacketId == id);
            if (row is null) return Results.NotFound();
            var number = Blank(req.DrawingNumber);
            var revision = Blank(req.Revision);
            if (number?.Length > 100 || (revision?.Length ?? 0) > 20 || (req.Title?.Trim().Length ?? 0) > 300) return Validate.Problem("The drawing number, title or revision is too long.");
            row.DrawingNumber = number; row.Title = Blank(req.Title); row.Revision = revision;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "development", id.ToString(), "Edited a drawing kept on the packet. The revision was not bumped.");
            return Results.Ok(new { id = row.Id });
        }).RequireAny();

        g.MapPost("/{id:guid}/tests", async (Guid id, HttpRequest request, TorqdDb db, FileService files, CurrentUser current, CancellationToken ct) =>
        {
            if (!await db.DevelopmentPackets.AnyAsync(p => p.Id == id, ct)) return Results.NotFound();
            if (!request.HasFormContentType) return Validate.Problem("Send the test report as a form upload.");
            var file = (await request.ReadFormAsync(ct)).Files.FirstOrDefault();
            if (file is null) return Validate.Problem("Choose the test report.");
            var name = Path.GetFileName(file.FileName);
            if (file.Length > 20L * 1024 * 1024) return Validate.Problem("A test report can be up to 20 MB.");
            await using var s = file.OpenReadStream();
            var added = await files.AddOwnedAsync(TestScope, id, null, name, s, await FileEndpoints.ActorAsync(current), "Test report on the development packet", ct);
            if (added.File is null || added.Outcome != "created") return Validate.Problem(added.Message ?? "Couldn't save the test report.", added.Outcome == "conflict" ? 409 : 400);
            var link = new DevelopmentLink { PacketId = id, Kind = "test", TargetId = added.File.Id, Label = name, CreatedByName = (await current.GetAsync())?.DisplayName };
            db.DevelopmentLinks.Add(link);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { id = link.Id, fileId = added.File.Id });
        }).RequireAny();

        g.MapGet("/{id:guid}/files/{fileId:guid}", async (Guid id, Guid fileId, bool? inline, TorqdDb db, IFileStore store, CancellationToken ct) =>
        {
            var f = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == fileId && x.OwnerId == id && (x.Scope == DrawingScope || x.Scope == TestScope), ct);
            if (f is null) return Results.NotFound();
            var v = await db.FileVersions.AsNoTracking().FirstAsync(x => x.FileId == f.Id && x.Number == f.CurrentVersion, ct);
            return Results.File(await store.OpenReadAsync(v.StorageKey, ct), f.ContentType, inline == true ? null : f.Name);
        }).RequireAny();

        g.MapPost("/{id:guid}/release", async (Guid id, ReleaseSave req, TorqdDb db, CurrentUser current, AuditTrail audit, IFileStore store, CancellationToken ct) =>
        {
            var p = await db.DevelopmentPackets.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (p is null) return Results.NotFound();
            var choice = (req.Choice ?? "").Trim().ToLowerInvariant();
            if (choice is not ("production" or "sell")) return Validate.Problem("Pick released to production or released to sell.");
            if (p.ReleaseChoice is not null && p.ReleaseChoice != choice) return Validate.Problem("This packet was already released. That choice stays as it was.", 409);
            if (req.AddPart && p.ProductLineId is null) return Validate.Problem("Pick a product line before adding the part to the Part Master.");
            var me = (await current.GetAsync())!;
            Guid? partId = p.ReleasedPartId;
            var partNote = (string?)null;
            if (req.AddPart && partId is not null)
                partNote = "The part is already in the Part Master, so it was left as it is.";
            else if (req.AddPart && partId is null)
            {
                var existing = await db.Parts.AsNoTracking().FirstOrDefaultAsync(x => x.PartKey == p.PartKey, ct);
                if (existing is not null)
                {
                    partId = existing.Id;
                    partNote = "The part number is already in the Part Master, so it was left as it is.";
                }
                else
                {
                    var part = new Part
                    {
                        ProductLineId = p.ProductLineId!.Value, PartNumber = p.PartNumber, PartKey = p.PartKey,
                        Description = p.Description, CreatedByName = me.DisplayName, UpdatedByName = me.DisplayName,
                    };
                    db.Parts.Add(part);
                    partId = part.Id;
                    partNote = "Added to the Part Master. No revision was changed.";
                }
            }
            var drawingNotes = new List<object>();
            if (req.AddDrawings)
            {
                var drawings = await db.DevelopmentDrawings.Where(d => d.PacketId == id).ToListAsync(ct);
                foreach (var d in drawings)
                    drawingNotes.Add(await AddDrawingAsync(db, store, p, d, me.DisplayName, ct));
            }
            if (p.Status == "Open")
            {
                p.Status = choice == "production" ? "Released to production" : "Released to sell";
                p.ReleaseChoice = choice; p.ReleasedAt = DateTime.UtcNow; p.ReleasedById = me.Id; p.ReleasedByName = me.DisplayName;
            }
            p.ReleasedPartId = partId ?? p.ReleasedPartId;
            p.UpdatedAt = DateTime.UtcNow; p.UpdatedByName = me.DisplayName;
            await db.SaveChangesAsync(ct);
            await audit.RecordAsync("edit", "development", id.ToString(), $"Released {p.PartNumber} to {choice}. No revision was changed.");
            return Results.Ok(new { id, p.Status, p.ReleaseChoice, partId = p.ReleasedPartId, partNote, drawings = drawingNotes });
        }).RequireAny();

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit, FileService files) =>
        {
            var p = await db.DevelopmentPackets.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (p.Status != "Open") return Validate.Problem("A released packet stays as the history of that release.", 409);
            var owned = await db.Files.Where(f => f.OwnerId == id && (f.Scope == DrawingScope || f.Scope == TestScope)).ToListAsync();
            db.DevelopmentPackets.Remove(p);
            await db.SaveChangesAsync();
            foreach (var f in owned) await files.DeleteFileAsync(f, default);
            await audit.RecordAsync("delete", "development", id.ToString(), $"Deleted the development packet for {p.PartNumber}");
            return Results.NoContent();
        }).RequireAny();
    }

    static async Task<string?> ApplyAsync(TorqdDb db, DevelopmentPacket p, PacketSave req)
    {
        var number = (req.PartNumber ?? "").Trim();
        if (number.Length == 0) return "Type the part number.";
        if (number.Length > 100) return "Keep the part number to 100 characters.";
        if ((req.Description?.Length ?? 0) > 500) return "Keep the description to 500 characters.";
        var key = number.ToLowerInvariant();
        if (await db.DevelopmentPackets.AnyAsync(x => x.PartKey == key && x.Id != p.Id)) return "There's already a development packet for that part number.";
        if (req.ProductLineId is { } line && !await db.ProductLines.AnyAsync(l => l.Id == line)) return "That product line doesn't exist.";
        p.PartNumber = number; p.PartKey = key; p.Description = Blank(req.Description); p.ProductLineId = req.ProductLineId;
        return null;
    }

    static async Task<object> AddDrawingAsync(TorqdDb db, IFileStore store, DevelopmentPacket packet, DevelopmentDrawing row, string? by, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(row.DrawingNumber))
            return new { id = row.Id, outcome = "skipped", message = "Left on the packet because it has no drawing number." };
        var key = DrawingKeys.Key(row.DrawingNumber);
        if (await db.Drawings.AnyAsync(d => d.NumberKey == key, ct))
            return new { id = row.Id, number = row.DrawingNumber, outcome = "left", message = "A drawing with that number is already in Drawings, so it was left as it is." };
        var file = await db.Files.AsNoTracking().FirstOrDefaultAsync(f => f.Id == row.FileId, ct);
        if (file is null) return new { id = row.Id, outcome = "skipped", message = "The packet's drawing file wasn't found." };
        var ver = await db.FileVersions.AsNoTracking().FirstAsync(v => v.FileId == file.Id && v.Number == file.CurrentVersion, ct);
        var storage = StorageKeys.New();
        await using (var src = await store.OpenReadAsync(ver.StorageKey, ct))
            await store.PutAsync(storage, src, file.ContentType, ct);
        var drawing = new Drawing
        {
            DrawingNumber = row.DrawingNumber.Trim(), NumberKey = key, Title = row.Title, ProductLineId = packet.ProductLineId,
            CreatedByName = by, UpdatedByName = by,
        };
        drawing.Revisions.Add(new DrawingRevision
        {
            Seq = 1, Revision = row.Revision ?? "", Status = RevisionStatus.Released, FileName = file.Name, StorageKey = storage,
            ContentType = file.ContentType, Size = file.Size, CreatedByName = by, StatusChangedAt = DateTime.UtcNow, StatusChangedByName = by,
            Note = "Added from a development packet. The revision was not changed.",
        });
        db.Drawings.Add(drawing);
        return new { id = row.Id, number = row.DrawingNumber, outcome = "added", drawingId = drawing.Id };
    }

    static async Task<object> DetailAsync(TorqdDb db, DevelopmentPacket p)
    {
        var line = p.ProductLineId is { } lid ? await db.ProductLines.AsNoTracking().Where(l => l.Id == lid).Select(l => l.Name).FirstOrDefaultAsync() : null;
        var notes = await db.DevelopmentNotes.AsNoTracking().Where(n => n.PacketId == p.Id).OrderBy(n => n.CreatedAt)
            .Select(n => new { n.Id, n.Text, n.CreatedAt, n.AuthorName }).ToListAsync();
        var drawings = await (
            from d in db.DevelopmentDrawings.AsNoTracking().Where(d => d.PacketId == p.Id)
            join f in db.Files.AsNoTracking() on d.FileId equals f.Id
            select new { d.Id, d.FileId, d.DrawingNumber, d.Title, d.Revision, fileName = f.Name, f.Size }).ToListAsync();
        var links = await db.DevelopmentLinks.AsNoTracking().Where(l => l.PacketId == p.Id).OrderBy(l => l.CreatedAt).ToListAsync();
        var formIds = links.Where(l => l.Kind == "form").Select(l => l.TargetId).ToList();
        var forms = await db.FilledForms.AsNoTracking().Where(f => formIds.Contains(f.Id))
            .Select(f => new { f.Id, f.Reference, f.Status, title = db.FormTemplates.Where(t => t.Id == f.TemplateId).Select(t => t.Title).FirstOrDefault() }).ToListAsync();
        var woIds = links.Where(l => l.Kind == "work-order").Select(l => l.TargetId).ToList();
        var orders = await db.WorkOrders.AsNoTracking().Where(w => woIds.Contains(w.Id)).Select(w => new { w.Id, w.Number, w.Title, w.Status }).ToListAsync();
        var testIds = links.Where(l => l.Kind == "test").Select(l => l.TargetId).ToList();
        var tests = await db.Files.AsNoTracking().Where(f => testIds.Contains(f.Id)).Select(f => new { f.Id, f.Name, f.Size }).ToListAsync();
        return new
        {
            p.Id, p.PartNumber, p.Description, p.ProductLineId, lineName = line, p.Status, p.ReleaseChoice, p.ReleasedAt, p.ReleasedByName, p.ReleasedPartId,
            p.CreatedAt, p.CreatedByName, p.UpdatedAt, p.UpdatedByName, notes, drawings,
            links = links.Select(l => new
            {
                l.Id, l.Kind, l.TargetId, l.Label, l.CreatedAt,
                form = forms.FirstOrDefault(f => f.Id == l.TargetId),
                workOrder = orders.FirstOrDefault(w => w.Id == l.TargetId),
                test = tests.FirstOrDefault(f => f.Id == l.TargetId),
            }),
        };
    }

    static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
