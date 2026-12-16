using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Engineering;
using Torqd.Api.Files;
using Torqd.Api.Forms;
using Torqd.Api.Services;

namespace Torqd.Api.Work;

/// <summary>Sequfloh's structured findings on a work order. Every field is optional and stays blank until someone types it.</summary>
public record WoFound(DateOnly? DateDiscovered, string? DiscoveredBy, string? PurchaseOrder, int? QtyAffected, string? WarrantyClaim, string? RecallNumber, string? RepairMethod);
public record WoPartLine(string PartNumber, string? Description, decimal Quantity, string? Notes);
/// <summary>PartNumber: the number the part was found by (an OR #, NAPA or other number of that part); it goes on the order instead of the
/// Part Master number, as in QualGuard IQ. Left out, or not one of the part's numbers, the Part Master number is used.</summary>
public record WoCreate(Guid TypeId, string Title, Guid? PartId, string? Customer, int? Quantity, string? Notes, bool SignOffRequired,
    Guid? WorkInstructionId, Guid? ValidationFormId, List<WoPartLine>? Parts, bool StartNow = false, Guid? ProjectId = null, string? PartNumber = null,
    string? Priority = null, string? Findings = null, string? WorkCompleted = null, bool Include8D = false, WoFound? Found = null, List<Guid>? DrawingIds = null, DateOnly? DueDate = null,
    Guid? AssignedUserId = null, Guid? SiteId = null);
public record WoSave(string Title, Guid? PartId, string? Customer, int? Quantity, string? Notes, bool SignOffRequired,
    Guid? WorkInstructionId, Guid? ValidationFormId, string? PartNumber = null, string? Priority = null, string? Findings = null, string? WorkCompleted = null, bool Include8D = false, WoFound? Found = null, DateOnly? DueDate = null, Guid? SiteId = null);
public record WoNumber(string? Number);
public record WoReason(string? Reason);
/// <summary>Closing an order. For an FAI order, FaiResult ("Pass" or "Fail") is required; ConcessionReason only goes with a Fail.</summary>
public record WoClose(string? Reason, string? FaiResult = null, string? ConcessionReason = null);
/// <summary>An engineering reviewer's decision on an FAI order that failed: "concession" or "not-accepted", with a note.</summary>
public record FaiDecision(string? Decision, string? Note);
public record WoCrewAdd(Guid UserId);
public record WoDrawingLink(Guid DrawingId);

/// <summary>A drawing already linked to a part, with the revision to open and a Jinbo or Sensen label when one is known.</summary>
public sealed record PartDrawingPick(Guid Id, string DrawingNumber, string? Title, Guid? RevisionId, string? Revision, string? RevisionStatus, string? FolderPath, string? Vendor, string? Source, bool IsOld = false);
sealed record WoLinkedDrawing(Guid Id, string Number, string? Title, string? Vendor, string? Revision, Guid? RevisionId, string? FileName, string? Status, DateTime LinkedAt, string? LinkedByName, string? FolderPath, string? Source);

/// <summary>Work orders: every type, opt-in sign-off, repair parts lists and work instructions, FAI drawings and validation forms, crew, closer and clocks.</summary>
public record WoFillRequest(string? FileName = null);

public static class WorkOrderEndpoints
{
    /// <summary>The sign-off note recorded when the person closing an order without a separate sign-off signs it off as completed.</summary>
    public const string CompletedNote = "Completed";

    public static void MapWorkOrders(this WebApplication app)
    {
        var g = app.MapGroup("/api/wo");

        // ---------- Lists ----------
        g.MapGet("", async (string? status, Guid? typeId, Guid? lineId, string? q, bool? mine, string? kind, string? today, string? sort, TorqdDb db, CurrentUser current) =>
        {
            var w = db.WorkOrders.AsNoTracking().AsQueryable();
            w = ByStatus(w, status, today);
            if (typeId is { } t) w = w.Where(x => x.TypeId == t);
            if (!string.IsNullOrWhiteSpace(kind))
            {
                var k = kind.Trim().ToLowerInvariant();
                var typeIds = await db.WorkOrderTypes.Where(x => x.Kind == k).Select(x => x.Id).ToListAsync();
                w = w.Where(x => typeIds.Contains(x.TypeId));
            }
            if (lineId is { } l) w = w.Where(x => x.ProductLineId == l);
            if (mine == true && await current.GetAsync() is { } me) w = w.Where(x => db.WorkOrderCrew.Any(c => c.WorkOrderId == x.Id && c.UserId == me.Id));
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{SystemEndpoints.EscapeLike(q.Trim())}%";
                w = w.Where(x => EF.Functions.ILike(x.Number, like, "\\") || EF.Functions.ILike(x.Title, like, "\\") || EF.Functions.ILike(x.PartNumber ?? "", like, "\\") || EF.Functions.ILike(x.Customer ?? "", like, "\\"));
            }
            var list = await Sorted(w, sort, status).Take(2000).ToListAsync();
            return Results.Ok(await Cards(db, list));
        }).RequireAny(Permissions.WoView);

        // The Shop Floor: every open order (listed the moment it is made), today's closed orders, and who is clocked in.
        g.MapGet("/board", async (DateTime? since, TorqdDb db) =>
        {
            var from = (since ?? DateTime.UtcNow.AddHours(-24)).ToUniversalTime();
            var open = await db.WorkOrders.AsNoTracking().Where(x => WoStatus.Open.Contains(x.Status)).OrderBy(x => x.CreatedAt).ToListAsync();
            var closed = await db.WorkOrders.AsNoTracking().Where(x => x.Status == WoStatus.Closed && x.ClosedAt >= from).OrderByDescending(x => x.ClosedAt).Take(60).ToListAsync();
            var cards = await Cards(db, open.Concat(closed).ToList());
            var running = await db.TimeEntries.AsNoTracking().Where(t => t.EndedAt == null).OrderBy(t => t.StartedAt)
                .Select(t => new { t.UserId, t.UserName, t.WorkOrderId, t.Activity, t.StartedAt, workOrderNumber = db.WorkOrders.Where(w => w.Id == t.WorkOrderId).Select(w => w.Number).FirstOrDefault() })
                .ToListAsync();
            return Results.Ok(new
            {
                serverNow = DateTime.UtcNow,
                counts = new
                {
                    inWork = open.Count(x => x.Status == WoStatus.InWork),
                    unclaimed = open.Count(x => x.Status == WoStatus.New),
                    onHold = open.Count(x => x.Status == WoStatus.OnHold),
                    closedToday = closed.Count,
                },
                orders = cards,
                onFloor = running,
            });
        }).RequireAny(Permissions.WoView);

        // ---------- Pickers for the new-order form ----------
        g.MapGet("/parts", async (string? q, TorqdDb db) =>
        {
            var p = db.Parts.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{SystemEndpoints.EscapeLike(q.Trim())}%";
                p = p.Where(x => EF.Functions.ILike(x.PartNumber, like, "\\") || EF.Functions.ILike(x.Description ?? "", like, "\\")
                    || EF.Functions.ILike(x.Upc ?? "", like, "\\") || EF.Functions.ILike(x.Attributes ?? "", like, "\\"));
            }
            var key = q?.Trim().ToLowerInvariant();
            var parts = await p.OrderBy(x => x.PartKey == key ? 0 : 1).ThenBy(x => x.PartKey).Take(25).ToListAsync();
            var byPart = await DrawingsForPartsAsync(db, parts.Select(x => x.Id).ToList());
            var lineIds = parts.Select(x => x.ProductLineId).Distinct().ToList();
            var lineNames = await db.ProductLines.Where(l => lineIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Name);
            var result = new List<object>();
            foreach (var x in parts)
            {
                var dwgs = byPart.GetValueOrDefault(x.Id) ?? [];
                var choose = DrawingMatch.BothVendors(dwgs.Select(d => d.Source));
                result.Add(new
                {
                    x.Id, x.PartNumber, x.Description, x.Customer, x.ProductLineId, matched = MatchedNumber(x, q),
                    lineName = lineNames.GetValueOrDefault(x.ProductLineId),
                    drawing = choose || dwgs.Count == 0 ? null : dwgs[0],
                    drawings = dwgs,
                });
            }
            return Results.Ok(result);
        }).RequireAny(Permissions.WoView);

        g.MapGet("/work-instructions", async (TorqdDb db) => Results.Ok(await (await WiAvailable.Query(db))
            .OrderBy(w => w.NumberKey)
            .Select(w => new { w.Id, w.Number, w.Title, w.Status, revision = db.WorkInstructionRevisions.Where(r => r.WorkInstructionId == w.Id).OrderByDescending(r => r.Seq).Select(r => r.Revision).FirstOrDefault() })
            .ToListAsync())).RequireAny(Permissions.WoView);

        // FAI validation forms come from the Forms library. Forms a person assigned to the part's product line are listed first; nothing is picked for you.
        g.MapGet("/validation-forms", async (Guid? partId, TorqdDb db) =>
        {
            var lineId = partId is { } p ? await db.Parts.Where(x => x.Id == p).Select(x => (Guid?)x.ProductLineId).FirstOrDefaultAsync() : null;
            var lineName = lineId is { } l ? await db.ProductLines.Where(x => x.Id == l).Select(x => x.Name).FirstOrDefaultAsync() : null;
            var assigned = lineId is { } l2 ? await db.FormAssignments.Where(a => a.ProductLineId == l2).Select(a => a.TemplateId).ToListAsync() : [];
            var forms = await db.FormTemplates.AsNoTracking().Where(t => !t.IsRetired && (t.Kind == FormKind.Validation || t.Kind == FormKind.Fai))
                .OrderBy(t => t.SortOrder).ThenBy(t => t.TitleKey)
                .Select(t => new { t.Id, t.Title, t.Kind, t.Category, fileName = db.Files.Where(f => f.Id == t.FileId).Select(f => f.Name).FirstOrDefault() }).ToListAsync();
            return Results.Ok(new { lineName, assigned = forms.Where(f => assigned.Contains(f.Id)), others = forms.Where(f => !assigned.Contains(f.Id)) });
        }).RequireAny(Permissions.WoView);

        g.MapGet("/people", async (TorqdDb db) => Results.Ok(await db.Users.AsNoTracking().Where(u => u.IsActive).OrderBy(u => u.DisplayName)
            .Select(u => new { u.Id, u.DisplayName }).ToListAsync())).RequireAny(Permissions.WoEdit, Permissions.WoCreate, Permissions.TimeManage, Permissions.InspCreate, Permissions.InspManage);

        // Drawings the order form can pick, without needing Engineering access. The files themselves are never changed.
        // Same drawing number can exist in more than one folder; each match is returned with its folder path.
        g.MapGet("/drawings", async (string? q, TorqdDb db) =>
        {
            if (string.IsNullOrWhiteSpace(q)) return Results.Ok(Array.Empty<object>());
            var like = $"%{SystemEndpoints.EscapeLike(q.Trim())}%";
            var found = await db.Drawings.AsNoTracking()
                .Where(d => EF.Functions.ILike(d.DrawingNumber, like, "\\") || EF.Functions.ILike(d.Title ?? "", like, "\\"))
                .OrderBy(d => d.NumberKey).ThenBy(d => d.Id)
                .Take(200)
                .Select(d => new
                {
                    d.Id, d.DrawingNumber, d.Title, d.Vendor, d.FolderId,
                    revisionId = db.DrawingRevisions.Where(r => r.DrawingId == d.Id).OrderByDescending(r => r.Status == RevisionStatus.Released ? 1 : 0).ThenByDescending(r => r.Seq).Select(r => (Guid?)r.Id).FirstOrDefault(),
                    revision = db.DrawingRevisions.Where(r => r.DrawingId == d.Id).OrderByDescending(r => r.Status == RevisionStatus.Released ? 1 : 0).ThenByDescending(r => r.Seq).Select(r => r.Revision).FirstOrDefault(),
                    revisionStatus = db.DrawingRevisions.Where(r => r.DrawingId == d.Id).OrderByDescending(r => r.Status == RevisionStatus.Released ? 1 : 0).ThenByDescending(r => r.Seq).Select(r => r.Status).FirstOrDefault(),
                }).ToListAsync();
            var paths = await DrawingFolderPathsAsync(db);
            return Results.Ok(found.Select(d =>
            {
                var folderPath = d.FolderId is { } fid && paths.TryGetValue(fid, out var p) ? p : null;
                return new
                {
                    d.Id, d.DrawingNumber, d.Title, d.Vendor, d.revisionId, d.revision, d.revisionStatus, folderPath,
                    source = DrawingMatch.Label(d.Vendor, folderPath, d.Title),
                };
            }));
        }).RequireAny(Permissions.WoView);

        g.MapGet("/parts/{partId:guid}/drawings", async (Guid partId, TorqdDb db) =>
        {
            if (!await db.Parts.AnyAsync(p => p.Id == partId)) return Results.NotFound();
            var byPart = await DrawingsForPartsAsync(db, [partId]);
            return Results.Ok(byPart.GetValueOrDefault(partId) ?? []);
        }).RequireAny(Permissions.WoView);

        g.MapGet("/export", async (string? format, string? status, Guid? typeId, string? q, string? today, string? sort, TorqdDb db) =>
        {
            var w = db.WorkOrders.AsNoTracking().AsQueryable();
            w = ByStatus(w, status, today);
            if (typeId is { } t) w = w.Where(x => x.TypeId == t);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{SystemEndpoints.EscapeLike(q.Trim())}%";
                w = w.Where(x => EF.Functions.ILike(x.Number, like, "\\") || EF.Functions.ILike(x.Title, like, "\\") || EF.Functions.ILike(x.PartNumber ?? "", like, "\\") || EF.Functions.ILike(x.Customer ?? "", like, "\\"));
            }
            var list = await Sorted(w, sort, status).Take(20000).ToListAsync();
            var types = await db.WorkOrderTypes.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name);
            var lines = await db.ProductLines.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name);
            var ids = list.Select(x => x.Id).ToList();
            var crew = (await db.WorkOrderCrew.AsNoTracking().Where(c => ids.Contains(c.WorkOrderId)).ToListAsync()).ToLookup(c => c.WorkOrderId);
            var now = DateTime.UtcNow;
            var mins = (await db.TimeEntries.AsNoTracking().Where(x => x.WorkOrderId != null && ids.Contains(x.WorkOrderId.Value)).ToListAsync())
                .GroupBy(x => x.WorkOrderId!.Value).ToDictionary(g2 => g2.Key, g2 => g2.Sum(e => WorkClock.Minutes(e, now)));
            var siteIds = list.Where(x => x.SiteId != null).Select(x => x.SiteId!.Value).Distinct().ToList();
            var sites = await db.Sites.AsNoTracking().Where(s => siteIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name);
            string[] head = ["Number", "Type", "Description", "Status", "Part number", "Product line", "Customer", "Quantity", "Due date", "Sign-off", "Crew", "Hours", "Created (UTC)", "Created by", "Closed (UTC)", "Closed by", "Site"];
            var data = list.Select(x => new object?[]
            {
                x.Number, types[x.TypeId], x.Title, x.Status, x.PartNumber, x.ProductLineId is { } l && lines.TryGetValue(l, out var ln) ? ln : null, x.Customer, x.Quantity, x.DueDate,
                x.SignedOffAt is not null ? (x.SignOffRequired ? $"Signed by {x.SignedOffByName}" : $"Completed by {x.SignedOffByName}") : x.SignOffRequired ? "Needed" : "",
                string.Join("; ", crew[x.Id].Select(c => c.UserName)), Math.Round((mins.TryGetValue(x.Id, out var m) ? m : 0) / 60, 2),
                x.CreatedAt, x.CreatedByName, x.ClosedAt, x.ClosedByName,
                x.SiteId is { } sid && sites.TryGetValue(sid, out var sn) ? sn : null,
            }).ToList();
            if (format == "xlsx")
            {
                using var wb = new ClosedXML.Excel.XLWorkbook();
                var ws = wb.AddWorksheet("Work orders");
                for (var c = 0; c < head.Length; c++) ws.Cell(1, c + 1).Value = head[c];
                for (var r = 0; r < data.Count; r++)
                    for (var c = 0; c < head.Length; c++)
                        ws.Cell(r + 2, c + 1).Value = data[r][c] switch { null => ClosedXML.Excel.Blank.Value, DateTime d => d, DateOnly d => d.ToDateTime(TimeOnly.MinValue), double d => d, int i => i, var o => o.ToString() };
                ws.Row(1).Style.Font.Bold = true;
                Services.DateFormats.Apply(ws);
                ws.Columns().AdjustToContents(1, Math.Min(data.Count + 1, 200));
                var ms = new MemoryStream(); wb.SaveAs(ms);
                return Results.File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "work-orders.xlsx");
            }
            var sb = new System.Text.StringBuilder(string.Join(",", head)).Append("\r\n");
            foreach (var r in data) sb.Append(string.Join(",", r.Select(v => CsvCell(v switch { null => "", DateTime d => Services.DateFormats.DateTime(d), DateOnly d => d.ToString("MM/dd/yyyy", System.Globalization.CultureInfo.InvariantCulture), double d => d.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), var o => o.ToString() ?? "" })))).Append("\r\n");
            return Results.File(System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv", "work-orders.csv");
        }).RequireAny(Permissions.WoView);

        // ---------- One order ----------
        g.MapGet("/{id:guid}", async (Guid id, TorqdDb db, CurrentUser current) =>
        {
            var w = await db.WorkOrders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            return w is null ? Results.NotFound() : Results.Ok(await DetailAsync(db, w, current));
        }).RequireAny(Permissions.WoView);

        g.MapPost("/{id:guid}/ncr", (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
            RaiseFromOrder(id, db, current, audit, fai: false)).RequireAny(Permissions.NcrCreate);

        g.MapPost("/{id:guid}/fai-ncr", (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
            RaiseFromOrder(id, db, current, audit, fai: true)).RequireAny(Permissions.NcrCreate);

        g.MapPost("", async (WoCreate req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var type = await db.WorkOrderTypes.FirstOrDefaultAsync(t => t.Id == req.TypeId);
            if (type is null || !type.IsActive) return Validate.Problem("Pick a work order type that is turned on.");
            if (Validate.Required(req.Title, "Description", 300) is { } err) return Validate.Problem(err);
            if (CheckLines(req.Parts) is { } perr) return Validate.Problem(perr);
            if (req.ProjectId is { } pid)
            {
                var proj = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pid);
                if (proj is null) return Validate.Problem("That project doesn't exist.");
                if (proj.Status != ProjectStatus.Open) return Validate.Problem("That project isn't open, so orders can't be made under it.", 409);
            }
            var (assignee, assignErr) = await AssigneeAsync(db, req.AssignedUserId);
            if (assignErr is not null) return Validate.Problem(assignErr);
            var me = (await current.GetAsync())!;
            var w = new WorkOrder { TypeId = type.Id, ProjectId = req.ProjectId, CreatedById = me.Id, CreatedByName = me.DisplayName, UpdatedByName = me.DisplayName };
            if (await ApplyAsync(db, w, type, new WoSave(req.Title, req.PartId, req.Customer, req.Quantity, req.Notes, req.SignOffRequired, req.WorkInstructionId, req.ValidationFormId, req.PartNumber, req.Priority, req.Findings, req.WorkCompleted, req.Include8D, req.Found, req.DueDate, req.SiteId), true) is { } aerr)
                return Validate.Problem(aerr);
            var drawingIds = (req.DrawingIds ?? []).Distinct().ToList();
            if (drawingIds.Count > 0 && await db.Drawings.CountAsync(d => drawingIds.Contains(d.Id)) != drawingIds.Count)
                return Validate.Problem("That drawing doesn't exist.");

            await using var tx = await db.Database.BeginTransactionAsync();
            await NumberAsync(db, w, type);
            db.WorkOrders.Add(w);
            if (assignee is not null) Assign(db, w, assignee);
            if (type.Kind == WoKind.Repair && req.Parts is { Count: > 0 })
                for (var i = 0; i < req.Parts.Count; i++) db.WorkOrderParts.Add(Line(w.Id, i + 1, req.Parts[i]));
            await db.SaveChangesAsync();
            await PersistDrawingLinksAsync(db, w, me.DisplayName, drawingIds);
            await FaiPartList.LinkNewOrderAsync(db, w, type.Kind);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await audit.RecordAsync("create", "work-order", w.Id.ToString(), $"Created work order {w.Number}");
            if (assignee is not null) await audit.RecordAsync("edit", "work-order", w.Id.ToString(), $"Assigned {assignee.DisplayName} to {w.Number}");
            if (req.StartNow && await current.HasAsync(Permissions.WoWork)) await StartAsync(db, w.Id, me, "claimed");
            return Results.Created($"/api/wo/{w.Id}", new { id = w.Id, number = w.Number });
        }).RequireAny(Permissions.WoCreate);

        g.MapPut("/{id:guid}", async (Guid id, WoSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var w = await db.WorkOrders.FirstOrDefaultAsync(x => x.Id == id);
            if (w is null) return Results.NotFound();
            if (!WoStatus.Open.Contains(w.Status)) return Validate.Problem("Reopen the order before editing it.", 409);
            if (Validate.Required(req.Title, "Description", 300) is { } err) return Validate.Problem(err);
            if (!req.SignOffRequired && w.SignedOffAt is not null) return Validate.Problem("This order is already signed off. Undo the sign-off first.", 409);
            var type = await db.WorkOrderTypes.FirstAsync(t => t.Id == w.TypeId);
            var partChanged = req.PartId != w.PartId;
            if (await ApplyAsync(db, w, type, req, false) is { } aerr) return Validate.Problem(aerr);
            if (type.Kind == WoKind.Fai && partChanged)
            {
                db.WorkOrderDrawingLinks.RemoveRange(await db.WorkOrderDrawingLinks.Where(l => l.WorkOrderId == w.Id).ToListAsync());
                await PersistDrawingLinksAsync(db, w, (await current.GetAsync())?.DisplayName);
            }
            w.UpdatedAt = DateTime.UtcNow; w.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "work-order", id.ToString(), $"Edited work order {w.Number}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.WoEdit);

        // Change the order's number. Numbers are the company's own and can be edited later, as in QualGuard IQ: the only rule is that two orders can't
        // share a number (compared without regard to case). The audit entry records the old and new number.
        g.MapPut("/{id:guid}/number", async (Guid id, WoNumber req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var w = await db.WorkOrders.FirstOrDefaultAsync(x => x.Id == id);
            if (w is null) return Results.NotFound();
            var n = req.Number?.Trim() ?? "";
            if (n.Length == 0) return Validate.Problem("Enter the number.");
            if (n.Length > 200) return Validate.Problem("The number can be at most 200 characters.");
            if (n == w.Number) return Results.Ok(new { number = n, changed = false });
            var key = n.ToUpperInvariant();
            if (key != w.NumberKey && await db.WorkOrders.AnyAsync(x => x.Id != id && x.NumberKey == key))
                return Validate.Problem($"A work order numbered {n} already exists. Enter a different number.", 409);
            var old = w.Number;
            w.Number = n; w.NumberKey = key;
            w.UpdatedAt = DateTime.UtcNow; w.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "work-order", id.ToString(), $"Changed work order number {old} to {n}");
            return Results.Ok(new { number = n, changed = true });
        }).RequireAny(Permissions.WoEdit);

        // The repair parts list, saved whole in the order shown (drag to reorder on screen).
        g.MapPut("/{id:guid}/parts", async (Guid id, List<WoPartLine> lines, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var w = await db.WorkOrders.FirstOrDefaultAsync(x => x.Id == id);
            if (w is null) return Results.NotFound();
            if (!WoStatus.Open.Contains(w.Status)) return Validate.Problem("Reopen the order before changing its parts list.", 409);
            if (CheckLines(lines) is { } err) return Validate.Problem(err);
            await db.WorkOrderParts.Where(p => p.WorkOrderId == id).ExecuteDeleteAsync();
            for (var i = 0; i < lines.Count; i++) db.WorkOrderParts.Add(Line(id, i + 1, lines[i]));
            w.UpdatedAt = DateTime.UtcNow; w.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "work-order", id.ToString(), $"Changed the parts list on {w.Number}");
            return Results.Ok(new { id, count = lines.Count });
        }).RequireAny(Permissions.WoEdit);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, IFileStore store, AuditTrail audit, CancellationToken ct) =>
        {
            var w = await db.WorkOrders.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (w is null) return Results.NotFound();
            // Logged time has to stay counted, so an order with any time on it can be cancelled but not deleted.
            if (await db.TimeEntries.AnyAsync(t => t.WorkOrderId == id, ct) || await db.CrewSessions.AnyAsync(c => c.WorkOrderId == id, ct))
                return Validate.Problem("This order has time logged, so it can't be deleted. Cancel it instead; the time stays counted.", 409);
            if (await db.Files.AnyAsync(f => f.WorkOrderId == id && f.LockedAt != null, ct))
                return Validate.Problem("This order has a completed form, which is locked, so it can't be deleted.", 409);
            var keys = await db.FileVersions.Where(v => db.Files.Any(f => f.Id == v.FileId && f.WorkOrderId == id)).Select(v => v.StorageKey).ToListAsync(ct);
            if (!await db.WorkOrderIssuedNumbers.AnyAsync(x => x.NumberKey == w.NumberKey, ct))
                db.WorkOrderIssuedNumbers.Add(new WorkOrderIssuedNumber { Number = w.Number, NumberKey = w.NumberKey });
            db.WorkOrders.Remove(w);
            await db.SaveChangesAsync(ct);
            foreach (var k in keys) { try { await store.DeleteAsync(k, ct); } catch { } }
            await audit.RecordAsync("delete", "work-order", id.ToString(), $"Deleted work order {w.Number}");
            return Results.NoContent();
        }).RequireAny(Permissions.WoDelete);

        g.MapPost("/{id:guid}/duplicate", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var src = await db.WorkOrders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (src is null) return Results.NotFound();
            var type = await db.WorkOrderTypes.FirstAsync(t => t.Id == src.TypeId);
            if (!type.IsActive) return Validate.Problem("This order's type is turned off, so it can't be duplicated.", 409);
            var lines = await db.WorkOrderParts.AsNoTracking().Where(p => p.WorkOrderId == id).OrderBy(p => p.Seq)
                .Select(p => new WoPartLine(p.PartNumber, p.Description, p.Quantity, p.Notes)).ToListAsync();
            return await CreateCopy(db, current, audit, src, type, lines);
        }).RequireAny(Permissions.WoCreate);

        // ---------- On the floor ----------
        g.MapPost("/{id:guid}/start", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var w = await db.WorkOrders.FirstOrDefaultAsync(x => x.Id == id);
            if (w is null) return Results.NotFound();
            if (w.Status != WoStatus.New && w.Status != WoStatus.InWork) return Validate.Problem(w.Status == WoStatus.OnHold ? "Resume the order first." : "This order isn't open.", 409);
            var me = (await current.GetAsync())!;
            var how = await db.WorkOrderCrew.AnyAsync(c => c.WorkOrderId == id) ? "joined" : "claimed";
            await StartAsync(db, id, me, how);
            await audit.RecordAsync("edit", "work-order", id.ToString(), $"{me.DisplayName} started on {w.Number}");
            return Results.Ok(new { id });
        }).RequireAny();

        g.MapPost("/{id:guid}/stop", async (Guid id, TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            var n = await WorkClock.StopMineAsync(db, me.Id, id);
            return Results.Ok(new { id, stopped = n });
        }).RequireAny();

        g.MapPost("/{id:guid}/hold", async (Guid id, WoReason req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            if (Validate.Required(req.Reason, "Reason", 500) is { } err) return Validate.Problem(err);
            return await Move(db, current, audit, id, [WoStatus.New, WoStatus.InWork], "Put on hold", async w =>
            {
                w.Status = WoStatus.OnHold; w.HoldReason = req.Reason!.Trim();
                await WorkClock.StopAllOnAsync(db, id);
            });
        }).RequireAny(Permissions.WoWork, Permissions.WoEdit);

        g.MapPost("/{id:guid}/resume", (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
            Move(db, current, audit, id, [WoStatus.OnHold], "Resumed", async w =>
            {
                w.Status = await db.WorkOrderCrew.AnyAsync(c => c.WorkOrderId == id) ? WoStatus.InWork : WoStatus.New;
                w.HoldReason = null;
            })).RequireAny(Permissions.WoWork, Permissions.WoEdit);

        g.MapPost("/{id:guid}/close", async (Guid id, WoClose req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var me = (await current.GetAsync())!;
            if ((req.Reason?.Length ?? 0) > 1000) return Validate.Problem("The closing note is too long.");
            var pre = await db.WorkOrders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (pre is not null && pre.SignedOffAt is null && (pre.SignOffRequired || await MoreSettings.OnAsync(db, "technicianSignoffRequired"))) return Validate.Problem("This order needs sign-off before it can close.", 409);
            var fai = pre is not null && await db.WorkOrderTypes.AsNoTracking().AnyAsync(t => t.Id == pre.TypeId && t.Kind == WoKind.Fai);
            var note = string.IsNullOrWhiteSpace(req.Reason) ? null : req.Reason.Trim();
            var plan = fai ? FaiClosePlan.For(req.FaiResult, req.ConcessionReason, note) : null;
            if (plan is { Error: { } planError }) return Validate.Problem(planError);
            return await Move(db, current, audit, id, WoStatus.Open, plan?.Verb ?? "Closed", async w =>
            {
                await WorkClock.StopAllOnAsync(db, id);
                w.HoldReason = null;
                if (plan is not null)
                {
                    w.FaiResult = plan.Result; w.FaiDisposition = plan.Disposition; w.FaiConcessionReason = plan.Reason; w.FaiResultNote = note;
                    w.FaiResultAt = DateTime.UtcNow; w.FaiResultByName = me.DisplayName;
                    w.FaiDecisionNote = null; w.FaiDecidedAt = null; w.FaiDecidedById = null; w.FaiDecidedByName = null;
                    if (plan.GoesToReview) { w.Status = WoStatus.FaiReview; return; }
                }
                w.Status = WoStatus.Closed; w.ClosedAt = DateTime.UtcNow; w.ClosedById = me.Id; w.ClosedByName = me.DisplayName;
                w.CloseNote = note;
                // An order without a separate sign-off is signed off by the person who completes it, so a closed order always shows signed off.
                if (!w.SignOffRequired) { w.SignedOffAt = w.ClosedAt; w.SignedOffById = me.Id; w.SignedOffByName = me.DisplayName; w.SignOffNote = CompletedNote; }
            }, plan?.AuditDetail);
        }).RequireAny(Permissions.WoClose);

        // FAI Engineering Review: failed FAI orders waiting for a decision, and those an engineer did not accept (kept visible with the note).
        g.MapGet("/fai-review", async (TorqdDb db) =>
        {
            var list = await db.WorkOrders.AsNoTracking().Where(x => x.Status == WoStatus.FaiReview || x.Status == WoStatus.FaiNotAccepted)
                .OrderBy(x => x.Status == WoStatus.FaiReview ? 0 : 1).ThenBy(x => x.FaiResultAt).ToListAsync();
            var cards = await Cards(db, list);
            return Results.Ok(list.Select((w, i) => new
            {
                card = cards[i], w.Id, w.Number, w.Title, w.Status, w.PartNumber, w.Customer,
                w.FaiResult, w.FaiDisposition, w.FaiConcessionReason, w.FaiResultNote, w.FaiResultAt, w.FaiResultByName,
                w.FaiDecisionNote, w.FaiDecidedAt, w.FaiDecidedByName,
            }));
        }).RequireAny(Permissions.WoView);

        g.MapPost("/{id:guid}/fai-decision", async (Guid id, FaiDecision req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var me = (await current.GetAsync())!;
            var concession = string.Equals(req.Decision, "concession", StringComparison.OrdinalIgnoreCase);
            if (!concession && !string.Equals(req.Decision, "not-accepted", StringComparison.OrdinalIgnoreCase)) return Validate.Problem("Pick Pass with concession or Not accepted.");
            if (concession)
            {
                var open = await db.WorkOrders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
                if (open is not null && (open.SignOffRequired || await MoreSettings.OnAsync(db, "technicianSignoffRequired")) && open.SignedOffAt is null)
                    return Validate.Problem("This order needs sign-off before it can close.", 409);
            }
            if (Validate.Required(req.Note, "Note", 1000) is { } err) return Validate.Problem(err);
            var note = req.Note!.Trim();
            return await Move(db, current, audit, id, [WoStatus.FaiReview], concession ? "Passed with concession" : "Did not accept the FAI result on", w =>
            {
                w.FaiDecisionNote = note; w.FaiDecidedAt = DateTime.UtcNow; w.FaiDecidedById = me.Id; w.FaiDecidedByName = me.DisplayName;
                if (concession)
                {
                    w.FaiDisposition = FaiResults.PassWithConcession;
                    w.Status = WoStatus.Closed; w.ClosedAt = w.FaiDecidedAt; w.ClosedById = me.Id; w.ClosedByName = me.DisplayName; w.CloseNote = note;
                    if (!w.SignOffRequired) { w.SignedOffAt = w.ClosedAt; w.SignedOffById = me.Id; w.SignedOffByName = me.DisplayName; w.SignOffNote = CompletedNote; }
                }
                else { w.FaiDisposition = FaiResults.NotAccepted; w.Status = WoStatus.FaiNotAccepted; }
                return Task.CompletedTask;
            }, $"FAI {(concession ? FaiResults.PassWithConcession : FaiResults.NotAccepted)} decided by {me.DisplayName}: {note}");
        }).RequireAny(Permissions.FaiReview);

        g.MapPost("/{id:guid}/reopen", (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
            Move(db, current, audit, id, [WoStatus.Closed, WoStatus.Cancelled, WoStatus.FaiNotAccepted], "Reopened", async w =>
            {
                w.FaiResult = null; w.FaiDisposition = null; w.FaiConcessionReason = null; w.FaiResultNote = null; w.FaiResultAt = null; w.FaiResultByName = null;
                w.FaiDecisionNote = null; w.FaiDecidedAt = null; w.FaiDecidedById = null; w.FaiDecidedByName = null;
                w.Status = await db.WorkOrderCrew.AnyAsync(c => c.WorkOrderId == id) ? WoStatus.InWork : WoStatus.New;
                w.ClosedAt = null; w.ClosedById = null; w.ClosedByName = null; w.CloseNote = null;
                if (!w.SignOffRequired) { w.SignedOffAt = null; w.SignedOffById = null; w.SignedOffByName = null; w.SignOffNote = null; }
                w.CancelledAt = null; w.CancelledByName = null; w.CancelReason = null;
            })).RequireAny(Permissions.WoClose);

        g.MapPost("/{id:guid}/cancel", async (Guid id, WoReason req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            if (Validate.Required(req.Reason, "Reason", 500) is { } err) return Validate.Problem(err);
            var me = (await current.GetAsync())!;
            return await Move(db, current, audit, id, WoStatus.Open, "Cancelled", async w =>
            {
                await WorkClock.StopAllOnAsync(db, id);
                w.Status = WoStatus.Cancelled; w.CancelledAt = DateTime.UtcNow; w.CancelledByName = me.DisplayName; w.CancelReason = req.Reason!.Trim(); w.HoldReason = null;
            });
        }).RequireAny(Permissions.WoCancel);

        g.MapPost("/{id:guid}/signoff", async (Guid id, WoReason req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var me = (await current.GetAsync())!;
            var pre = await db.WorkOrders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (pre is null) return Results.NotFound();
            if (!pre.SignOffRequired && !await MoreSettings.OnAsync(db, "technicianSignoffRequired")) return Validate.Problem("Sign-off wasn't turned on for this order.", 409);
            if (pre.SignedOffAt is not null) return Validate.Problem("Already signed off.", 409);
            return await Move(db, current, audit, id, WoStatus.Open, "Signed off", w =>
            {
                w.SignedOffAt = DateTime.UtcNow; w.SignedOffById = me.Id; w.SignedOffByName = me.DisplayName;
                w.SignOffNote = string.IsNullOrWhiteSpace(req.Reason) ? null : req.Reason.Trim();
                return Task.CompletedTask;
            });
        }).RequireAny(Permissions.WoSignOff);

        g.MapDelete("/{id:guid}/signoff", (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
            Move(db, current, audit, id, WoStatus.Open, "Undid sign-off on", w =>
            {
                w.SignedOffAt = null; w.SignedOffById = null; w.SignedOffByName = null; w.SignOffNote = null;
                return Task.CompletedTask;
            })).RequireAny(Permissions.WoSignOff);

        g.MapPost("/{id:guid}/crew", async (Guid id, WoCrewAdd req, TorqdDb db, AuditTrail audit) =>
        {
            var w = await db.WorkOrders.FirstOrDefaultAsync(x => x.Id == id);
            var u = await db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == req.UserId && x.IsActive);
            if (w is null) return Results.NotFound();
            if (u is null) return Validate.Problem("Pick an active user.");
            if (!await db.WorkOrderCrew.AnyAsync(c => c.WorkOrderId == id && c.UserId == u.Id))
            {
                db.WorkOrderCrew.Add(new WorkOrderCrew { WorkOrderId = id, UserId = u.Id, UserName = u.DisplayName, How = "assigned" });
                await db.SaveChangesAsync();
                await audit.RecordAsync("edit", "work-order", id.ToString(), $"Assigned {u.DisplayName} to {w.Number}");
            }
            return Results.Ok(new { id });
        }).RequireAny(Permissions.WoEdit);

        g.MapDelete("/{id:guid}/crew/{userId:guid}", async (Guid id, Guid userId, TorqdDb db, AuditTrail audit) =>
        {
            if (await db.TimeEntries.AnyAsync(t => t.WorkOrderId == id && t.UserId == userId))
                return Validate.Problem("This person has time on the order, so they stay on its crew.", 409);
            var c = await db.WorkOrderCrew.FirstOrDefaultAsync(x => x.WorkOrderId == id && x.UserId == userId);
            if (c is null) return Results.NotFound();
            db.WorkOrderCrew.Remove(c);
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "work-order", id.ToString(), $"Took {c.UserName} off the crew");
            return Results.NoContent();
        }).RequireAny(Permissions.WoEdit);

        g.MapPost("/{id:guid}/drawings", async (Guid id, WoDrawingLink req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var w = await db.WorkOrders.FirstOrDefaultAsync(x => x.Id == id);
            if (w is null) return Results.NotFound();
            if (!WoStatus.Open.Contains(w.Status)) return Validate.Problem("Reopen the order before editing it.", 409);
            if (await AddDrawingLinkAsync(db, w, req.DrawingId, (await current.GetAsync())?.DisplayName) is { } err) return Validate.Problem(err);
            await SyncDrawingSnapshotAsync(db, w);
            w.UpdatedAt = DateTime.UtcNow; w.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            var number = await db.Drawings.Where(d => d.Id == req.DrawingId).Select(d => d.DrawingNumber).FirstAsync();
            await audit.RecordAsync("edit", "work-order", id.ToString(), $"Linked drawing {number} to {w.Number}");
            return Results.Ok(new { id, drawingId = req.DrawingId });
        }).RequireAny(Permissions.WoEdit);

        g.MapDelete("/{id:guid}/drawings/{drawingId:guid}", async (Guid id, Guid drawingId, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var w = await db.WorkOrders.FirstOrDefaultAsync(x => x.Id == id);
            if (w is null) return Results.NotFound();
            if (!WoStatus.Open.Contains(w.Status)) return Validate.Problem("Reopen the order before editing it.", 409);
            var link = await db.WorkOrderDrawingLinks.FirstOrDefaultAsync(x => x.WorkOrderId == id && x.DrawingId == drawingId);
            if (link is null) return Results.NotFound();
            var number = await db.Drawings.Where(d => d.Id == drawingId).Select(d => d.DrawingNumber).FirstOrDefaultAsync();
            db.WorkOrderDrawingLinks.Remove(link);
            await SyncDrawingSnapshotAsync(db, w);
            w.UpdatedAt = DateTime.UtcNow; w.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "work-order", id.ToString(), $"Unlinked drawing {number} from {w.Number}");
            return Results.NoContent();
        }).RequireAny(Permissions.WoEdit);

        // ---------- Linked documents (opened full window from the order) ----------
        g.MapGet("/{id:guid}/drawing/file", async (Guid id, Guid? drawingId, bool? download, TorqdDb db, IFileStore store, HttpResponse response, CancellationToken ct) =>
        {
            var r = await LinkedRevisionAsync(db, id, drawingId, ct);
            if (r is null) return Results.NotFound();
            var loc = await DrawingFiles.LocateAsync(db, r, ct);
            if (loc is null) return Results.NotFound();
            return download == true ? Results.File(await store.OpenReadAsync(loc.StorageKey, ct), loc.ContentType, loc.FileName)
                : await FileServing.InlineAsync(loc.FileName, loc.ContentType, loc.StorageKey, store, response, ct);
        }).RequireAny(Permissions.WoView);

        g.MapGet("/{id:guid}/drawing/markups", async (Guid id, Guid? drawingId, TorqdDb db, CancellationToken ct) =>
        {
            var r = await LinkedRevisionAsync(db, id, drawingId, ct);
            if (r is null) return Results.Ok(Array.Empty<object>());
            return Results.Ok((await db.Markups.AsNoTracking().Where(m => m.RevisionId == r.Id).OrderBy(m => m.CreatedAt).ToListAsync(ct))
                .Select(m => new { m.Id, m.Page, m.Kind, geometry = JsonDocument.Parse(m.Geometry).RootElement, m.Color, m.Text, m.CreatedAt, m.CreatedByName, m.CreatedById }));
        }).RequireAny(Permissions.WoView);

        g.MapGet("/{id:guid}/wi/file", async (Guid id, bool? download, TorqdDb db, IFileStore store, HttpResponse response, CancellationToken ct) =>
        {
            var wiId = await db.WorkOrders.Where(w => w.Id == id).Select(w => w.WorkInstructionId).FirstOrDefaultAsync(ct);
            var r = wiId is null ? null : await db.WorkInstructionRevisions.AsNoTracking().Where(x => x.WorkInstructionId == wiId).OrderByDescending(x => x.Seq).FirstOrDefaultAsync(ct);
            if (r is null) return Results.NotFound();
            return download == true || !FileNames.Inline(r.FileName) ? Results.File(await store.OpenReadAsync(r.StorageKey, ct), r.ContentType, r.FileName)
                : await FileServing.InlineAsync(r.FileName, r.ContentType, r.StorageKey, store, response, ct);
        }).RequireAny(Permissions.WoView);

        g.MapGet("/{id:guid}/wi/preview", async (Guid id, TorqdDb db, IFileStore store, CancellationToken ct) =>
        {
            var wiId = await db.WorkOrders.Where(w => w.Id == id).Select(w => w.WorkInstructionId).FirstOrDefaultAsync(ct);
            var r = wiId is null ? null : await db.WorkInstructionRevisions.AsNoTracking().Where(x => x.WorkInstructionId == wiId).OrderByDescending(x => x.Seq).FirstOrDefaultAsync(ct);
            return r is null ? Results.NotFound() : await FileServing.PreviewAsync(r.FileName, r.StorageKey, r.Size, store, ct);
        }).RequireAny(Permissions.WoView);

        // Fill the validation form: makes this order's filled copy of the blank from the Forms library (once) and returns it. The blank is never written to.
        // The person can type a file name (the blank's extension is kept). Opening again returns the existing copy; the name is not changed.
        g.MapPost("/{id:guid}/validation/fill", async (Guid id, HttpRequest request, TorqdDb db, FormsService forms, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            WoFillRequest? req = null;
            if (request.ContentLength > 0 && request.HasJsonContentType())
                req = await request.ReadFromJsonAsync<WoFillRequest>(ct);
            var w = await db.WorkOrders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (w is null) return Results.NotFound();
            if (w.ValidationFormId is not { } tid) return Validate.Problem("No validation form is linked to this order.", 409);
            var existing = await db.FilledForms.AsNoTracking().Where(f => f.WorkOrderId == id && f.TemplateId == tid).OrderBy(f => f.CreatedAt).FirstOrDefaultAsync(ct);
            if (existing is not null) return Results.Ok(new { fileId = existing.FileId, filledId = existing.Id, created = false });
            var t = await db.FormTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == tid, ct);
            if (t is null) return Validate.Problem("The blank form is gone.", 404);
            var (f, err) = await forms.FillAsync(t, id, null, await FileEndpoints.ActorAsync(current), ct, req?.FileName);
            if (f is null) return Validate.Problem(err!, FileNames.IsNameProblem(err) ? 400 : 409);
            var filledName = await db.Files.Where(x => x.Id == f.FileId).Select(x => x.Name).FirstAsync(ct);
            await audit.RecordAsync("create", "work-order", id.ToString(), $"Started {t.Title} on {w.Number} as {filledName}");
            return Results.Ok(new { fileId = f.FileId, filledId = f.Id, created = true, fileName = filledName });
        }).RequireAny(Permissions.WoWork);

        // ---------- Files on the order: filled forms and attachments ----------
        g.MapPost("/{id:guid}/files", async (Guid id, HttpRequest request, TorqdDb db, FileService files, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            var w = await db.WorkOrders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (w is null) return Results.NotFound();
            if (!request.HasFormContentType) return Validate.Problem("Send the files as a form upload.");
            var form = await request.ReadFormAsync(ct);
            var me = await FileEndpoints.ActorAsync(current);
            var results = new List<object>();
            foreach (var f in form.Files)
            {
                var name = Path.GetFileName(f.FileName);
                await using var s = f.OpenReadStream();
                var r = await files.AddToWorkOrderAsync(id, name, s, me, null, ct);
                results.Add(new { name, outcome = r.Outcome, message = r.Message, fileId = r.File?.Id });
            }
            await audit.RecordAsync("create", "work-order", id.ToString(), $"Added {form.Files.Count} file(s) to {w.Number}");
            return Results.Ok(new { results });
        }).RequireAny(Permissions.WoWork);

        var wf = app.MapGroup("/api/wo-files");
        wf.MapGet("/{fid:guid}", async (Guid fid, TorqdDb db) =>
        {
            var f = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == fid && x.WorkOrderId != null);
            if (f is null) return Results.NotFound();
            var wo = await db.WorkOrders.AsNoTracking().Where(w => w.Id == f.WorkOrderId).Select(w => new { w.Id, w.Number, w.Status }).FirstAsync();
            var filled = await db.FilledForms.AsNoTracking().Where(x => x.FileId == fid)
                .Select(x => new { x.Id, x.Status, x.LockedAt, x.LockedByName, templateKind = db.FormTemplates.Where(t => t.Id == x.TemplateId).Select(t => t.Kind).FirstOrDefault(), templateTitle = db.FormTemplates.Where(t => t.Id == x.TemplateId).Select(t => t.Title).FirstOrDefault() }).FirstOrDefaultAsync();
            return Results.Ok(new { file = FileEndpoints.FileDto(f), workOrder = wo, filled });
        }).RequireAny(Permissions.WoView);

        wf.MapGet("/{fid:guid}/content", async (Guid fid, bool? inline, TorqdDb db, IFileStore store, HttpResponse response, CancellationToken ct) =>
        {
            var (f, v) = await FindWoFileAsync(db, fid, ct);
            if (f is null || v is null) return Results.NotFound();
            return inline == true ? await FileServing.InlineAsync(f.Name, f.ContentType, v.StorageKey, store, response, ct)
                : Results.File(await store.OpenReadAsync(v.StorageKey, ct), f.ContentType, f.Name);
        }).RequireAny(Permissions.WoView);

        wf.MapGet("/{fid:guid}/preview", async (Guid fid, TorqdDb db, IFileStore store, CancellationToken ct) =>
        {
            var (f, v) = await FindWoFileAsync(db, fid, ct);
            return f is null || v is null ? Results.NotFound() : await FileServing.PreviewAsync(f.Name, v.StorageKey, v.Size, store, ct);
        }).RequireAny(Permissions.WoView);

        // Upload a filled copy made outside the app (e.g. before the document server is set up). Keeps the same name as a new version.
        wf.MapPost("/{fid:guid}/version", async (Guid fid, HttpRequest request, TorqdDb db, FileService files, FormsService forms, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            var f = await db.Files.FirstOrDefaultAsync(x => x.Id == fid && x.WorkOrderId != null, ct);
            if (f is null) return Results.NotFound();
            if (await forms.LockedAsync(fid) is { } locked) return Validate.Problem(locked, 409);
            if (!await db.WorkOrders.AnyAsync(w => w.Id == f.WorkOrderId && WoStatus.Open.Contains(w.Status), ct)) return Validate.Problem("The order isn't open.", 409);
            if (!request.HasFormContentType || (await request.ReadFormAsync(ct)).Files.GetFile("file") is not { } up) return Validate.Problem("Choose the filled file.");
            if (!string.Equals(FileNames.Extension(up.FileName), FileNames.Extension(f.Name), StringComparison.OrdinalIgnoreCase))
                return Validate.Problem($"Upload a .{FileNames.Extension(f.Name)} file to replace {f.Name}.");
            await using var s = up.OpenReadStream();
            var r = await files.AddVersionAsync(f, s, await FileEndpoints.ActorAsync(current), "Uploaded filled copy", ct);
            if (r.Outcome != "versioned") return Validate.Problem(r.Message ?? "Couldn't save it.", 409);
            await audit.RecordAsync("edit", "work-order", f.WorkOrderId.ToString()!, $"Saved a new version of {f.Name}");
            return Results.Ok(new { id = fid, version = f.CurrentVersion });
        }).RequireAny(Permissions.WoWork);

        wf.MapDelete("/{fid:guid}", async (Guid fid, TorqdDb db, FileService files, AuditTrail audit, CancellationToken ct) =>
        {
            var f = await db.Files.FirstOrDefaultAsync(x => x.Id == fid && x.WorkOrderId != null, ct);
            if (f is null) return Results.NotFound();
            if (f.LockedAt is not null) return Validate.Problem(RecordLock.Message, 409);
            await db.WorkOrderTestFiles.Where(t => t.FileId == f.Id).ExecuteDeleteAsync(ct);
            await files.DeleteFileAsync(f, ct);
            await audit.RecordAsync("delete", "work-order", f.WorkOrderId.ToString()!, $"Deleted {f.Name} from the order");
            return Results.NoContent();
        }).RequireAny(Permissions.WoEdit);
    }

    // ---------- helpers ----------

    private static string CsvCell(string s)
    {
        if (s.Length > 0 && "=+-@\t\r".Contains(s[0])) s = "'" + s;
        return s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
    }

    private static async Task<(StoredFile?, FileVersion?)> FindWoFileAsync(TorqdDb db, Guid fid, CancellationToken ct)
    {
        var f = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == fid && x.WorkOrderId != null, ct);
        if (f is null) return (null, null);
        return (f, await db.FileVersions.AsNoTracking().FirstOrDefaultAsync(v => v.FileId == fid && v.Number == f.CurrentVersion, ct));
    }

    /// <summary>The drawing a person linked to the part, and the revision to use: the newest released one, or the newest if none is released yet.</summary>
    public static async Task<(Drawing?, DrawingRevision?)> LinkedDrawingAsync(TorqdDb db, Guid partId)
    {
        var dwgId = await (from l in db.PartDrawingLinks where l.PartId == partId join dw in db.Drawings on l.DrawingId equals dw.Id orderby dw.NumberKey select (Guid?)dw.Id).FirstOrDefaultAsync();
        if (dwgId is null) return (null, null);
        var d = await db.Drawings.AsNoTracking().FirstOrDefaultAsync(x => x.Id == dwgId);
        var revs = db.DrawingRevisions.AsNoTracking().Where(r => r.DrawingId == dwgId);
        var rev = await revs.Where(r => r.Status == RevisionStatus.Released).OrderByDescending(r => r.Seq).FirstOrDefaultAsync()
                  ?? await revs.OrderByDescending(r => r.Seq).FirstOrDefaultAsync();
        return (d, rev);
    }

    /// <summary>The newest released revision of a drawing, or the newest if none is released yet.</summary>
    public static async Task<DrawingRevision?> CurrentRevisionAsync(TorqdDb db, Guid drawingId)
    {
        var revs = db.DrawingRevisions.AsNoTracking().Where(r => r.DrawingId == drawingId);
        return await revs.Where(r => r.Status == RevisionStatus.Released).OrderByDescending(r => r.Seq).FirstOrDefaultAsync()
               ?? await revs.OrderByDescending(r => r.Seq).FirstOrDefaultAsync();
    }

    /// <summary>Every drawing someone already linked to the given parts, each with the revision to use, ordered by drawing number.</summary>
    public static async Task<Dictionary<Guid, List<PartDrawingPick>>> DrawingsForPartsAsync(TorqdDb db, List<Guid> partIds)
    {
        var result = partIds.Distinct().ToDictionary(id => id, _ => new List<PartDrawingPick>());
        if (result.Count == 0) return result;
        var rows = await (from l in db.PartDrawingLinks.AsNoTracking().Where(l => partIds.Contains(l.PartId))
                          join d in db.Drawings.AsNoTracking() on l.DrawingId equals d.Id
                          orderby l.PartId, d.NumberKey
                          select new { l.PartId, d.Id, d.DrawingNumber, d.Title, d.FolderId, d.Vendor }).ToListAsync();
        var paths = await DrawingFolderPathsAsync(db);
        // One query for every revision, then the current one of each drawing is picked in memory.
        var drawingIds = rows.Select(r => r.Id).Distinct().ToList();
        var revs = await db.DrawingRevisions.AsNoTracking().Where(r => drawingIds.Contains(r.DrawingId)).ToListAsync();
        var current = revs.GroupBy(r => r.DrawingId).ToDictionary(g => g.Key,
            g => g.Where(r => r.Status == RevisionStatus.Released).OrderByDescending(r => r.Seq).FirstOrDefault() ?? g.OrderByDescending(r => r.Seq).First());
        foreach (var byPart in rows.GroupBy(r => r.PartId))
        {
            var picks = new List<PartDrawingPick>();
            foreach (var row in byPart)
            {
                current.TryGetValue(row.Id, out var rev);
                var folderPath = row.FolderId is { } fid && paths.TryGetValue(fid, out var p) ? p : null;
                picks.Add(new PartDrawingPick(row.Id, row.DrawingNumber, row.Title, rev?.Id, rev?.Revision, rev?.Status, folderPath, row.Vendor, DrawingMatch.Label(row.Vendor, folderPath, row.Title),
                    DrawingMatch.IsOld(row.DrawingNumber, row.Title, folderPath)));
            }
            // A drawing marked OLD is only offered when the part has no other drawing, so the new one is never overshadowed by the old one.
            result[byPart.Key] = picks.Any(x => !x.IsOld) ? picks.Where(x => !x.IsOld).ToList() : picks;
        }
        return result;
    }

    /// <summary>Each drawing folder's path, like CSA Drawings/NAPA CSA drawings 1, so two cards with the same number can be told apart.</summary>
    public static async Task<Dictionary<Guid, string>> DrawingFolderPathsAsync(TorqdDb db)
    {
        var folders = await db.DrawingFolders.AsNoTracking().Select(f => new { f.Id, f.Name, f.ParentId }).ToListAsync();
        var byId = folders.ToDictionary(f => f.Id);
        var paths = new Dictionary<Guid, string>();
        string PathFor(Guid id)
        {
            if (paths.TryGetValue(id, out var cached)) return cached;
            var names = new List<string>();
            var seen = new HashSet<Guid>();
            Guid? cur = id;
            while (cur is { } fid && byId.TryGetValue(fid, out var f) && seen.Add(fid))
            {
                names.Add(f.Name);
                cur = f.ParentId;
            }
            names.Reverse();
            return paths[id] = string.Join("/", names);
        }
        foreach (var f in folders) PathFor(f.Id);
        return paths;
    }

    /// <summary>Adds a drawing to the order if it isn't already linked. Does not save. Returns an error when the drawing isn't there.</summary>
    public static async Task<string?> AddDrawingLinkAsync(TorqdDb db, WorkOrder w, Guid drawingId, string? by)
    {
        if (!await db.Drawings.AnyAsync(d => d.Id == drawingId)) return "That drawing doesn't exist.";
        if (db.WorkOrderDrawingLinks.Local.Any(l => l.WorkOrderId == w.Id && l.DrawingId == drawingId && db.Entry(l).State != EntityState.Deleted)
            || await db.WorkOrderDrawingLinks.AnyAsync(l => l.WorkOrderId == w.Id && l.DrawingId == drawingId))
            return null;
        var rev = await CurrentRevisionAsync(db, drawingId);
        db.WorkOrderDrawingLinks.Add(new WorkOrderDrawingLink { WorkOrderId = w.Id, DrawingId = drawingId, DrawingRevisionId = rev?.Id, LinkedByName = by, Method = "manual" });
        return null;
    }

    /// <summary>Keeps the order's single drawing fields in step with the first linked drawing, so the traveler and the original viewer still work.</summary>
    public static async Task SyncDrawingSnapshotAsync(TorqdDb db, WorkOrder w)
    {
        var links = (await db.WorkOrderDrawingLinks.Where(l => l.WorkOrderId == w.Id).ToListAsync())
            .Concat(db.WorkOrderDrawingLinks.Local.Where(l => l.WorkOrderId == w.Id))
            .Distinct()
            .Where(l => db.Entry(l).State != EntityState.Deleted)
            .ToList();
        if (links.Count == 0)
        {
            w.DrawingId = null; w.DrawingRevisionId = null; w.DrawingNumber = null; w.DrawingRevision = null;
            return;
        }
        var ids = links.Select(l => l.DrawingId).ToList();
        var firstId = await db.Drawings.AsNoTracking().Where(d => ids.Contains(d.Id)).OrderBy(d => d.NumberKey).Select(d => d.Id).FirstAsync();
        var first = links.First(l => l.DrawingId == firstId);
        var d = await db.Drawings.AsNoTracking().FirstAsync(x => x.Id == first.DrawingId);
        var rev = first.DrawingRevisionId is { } rid ? await db.DrawingRevisions.AsNoTracking().FirstOrDefaultAsync(r => r.Id == rid) : null;
        w.DrawingId = d.Id; w.DrawingNumber = d.DrawingNumber; w.DrawingRevisionId = first.DrawingRevisionId; w.DrawingRevision = rev?.Revision;
    }

    /// <summary>Writes the FAI auto-linked drawing and any extra picks into the link table, then keeps the order's drawing fields in step.</summary>
    public static async Task PersistDrawingLinksAsync(TorqdDb db, WorkOrder w, string? by, IEnumerable<Guid>? extraIds = null)
    {
        if (w.DrawingId is { } autoId) await AddDrawingLinkAsync(db, w, autoId, by);
        foreach (var did in (extraIds ?? []).Distinct()) await AddDrawingLinkAsync(db, w, did, by);
        if (db.WorkOrderDrawingLinks.Local.Any(l => l.WorkOrderId == w.Id && db.Entry(l).State != EntityState.Deleted)
            || await db.WorkOrderDrawingLinks.AnyAsync(l => l.WorkOrderId == w.Id))
            await SyncDrawingSnapshotAsync(db, w);
    }

    /// <summary>The revision file captured on the order, or on a specific linked drawing when drawingId is set.</summary>
    public static async Task<DrawingRevision?> LinkedRevisionAsync(TorqdDb db, Guid workOrderId, Guid? drawingId, CancellationToken ct)
    {
        if (drawingId is { } did)
        {
            var rid = await db.WorkOrderDrawingLinks.AsNoTracking().Where(l => l.WorkOrderId == workOrderId && l.DrawingId == did).Select(l => l.DrawingRevisionId).FirstOrDefaultAsync(ct);
            return rid is { } r ? await db.DrawingRevisions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == r, ct) : null;
        }
        return await (from w in db.WorkOrders.AsNoTracking() join d in db.DrawingRevisions.AsNoTracking() on w.DrawingRevisionId equals d.Id where w.Id == workOrderId select d).FirstOrDefaultAsync(ct);
    }

    private static async Task<string?> ApplyAsync(TorqdDb db, WorkOrder w, WorkOrderType type, WoSave r, bool creating)
    {
        if ((r.Customer?.Length ?? 0) > 200) return "Customer is too long.";
        if ((r.Notes?.Length ?? 0) > 4000) return "Notes are too long.";
        if (r.Quantity is < 0 or > 10_000_000) return "Quantity must be zero or more.";
        if ((r.Findings?.Length ?? 0) > 4000) return "Findings are too long.";
        if ((r.WorkCompleted?.Length ?? 0) > 4000) return "Work completed is too long.";
        if (await InspectionEndpoints.CheckPriorityAsync(db, r.Priority) is { } prErr) return prErr;
        var partChanged = creating || r.PartId != w.PartId;
        if (partChanged)
        {
            Part? part = null;
            if (r.PartId is { } pid && (part = await db.Parts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pid)) is null) return "That part doesn't exist.";
            w.PartId = part?.Id; w.PartNumber = part is null ? null : PartNumbers.NumberOnPart(part, r.PartNumber) ?? part.PartNumber; w.PartDescription = part?.Description; w.ProductLineId = part?.ProductLineId;
            w.DrawingId = null; w.DrawingRevisionId = null; w.DrawingNumber = null; w.DrawingRevision = null;
            if (type.Kind == WoKind.Fai && part is not null)
            {
                var picks = (await DrawingsForPartsAsync(db, [part.Id])).GetValueOrDefault(part.Id) ?? [];
                // Jinbo and Sensen are both linked: the tech picks the one that matches the unit. One drawing still comes in on its own.
                if (!DrawingMatch.BothVendors(picks.Select(p => p.Source)) && picks.Count > 0)
                {
                    var pick = picks[0];
                    w.DrawingId = pick.Id; w.DrawingNumber = pick.DrawingNumber; w.DrawingRevisionId = pick.RevisionId; w.DrawingRevision = pick.Revision;
                }
            }
        }
        if (type.Kind == WoKind.Repair)
        {
            if (r.WorkInstructionId is { } wi && !await (await WiAvailable.Query(db)).AnyAsync(x => x.Id == wi)) return "That work instruction isn't available.";
            w.WorkInstructionId = r.WorkInstructionId;
        }
        if (type.Kind == WoKind.Fai && r.ValidationFormId != w.ValidationFormId)
        {
            if (r.ValidationFormId is { } vf && !await db.FormTemplates.AnyAsync(x => x.Id == vf && !x.IsRetired && (x.Kind == FormKind.Validation || x.Kind == FormKind.Fai)))
                return "That validation form isn't available.";
            w.ValidationFormId = r.ValidationFormId;
        }
        w.Title = r.Title.Trim();
        w.Customer = Clean(r.Customer) ?? (partChanged && w.PartId is { } p2 ? await db.Parts.Where(x => x.Id == p2).Select(x => x.Customer).FirstOrDefaultAsync() : null);
        w.Quantity = r.Quantity; w.Notes = Clean(r.Notes); w.SignOffRequired = r.SignOffRequired;
        w.Priority = string.IsNullOrWhiteSpace(r.Priority) ? "Normal" : r.Priority.Trim();
        w.DueDate = r.DueDate;
            w.Findings = Clean(r.Findings);
            w.WorkCompleted = Clean(r.WorkCompleted);
            w.Include8D = type.Kind != WoKind.Fai && r.Include8D;
            if (await SiteEndpoints.CheckAsync(db, r.SiteId) is { } siteErr) return siteErr;
            w.SiteId = r.SiteId;
        if (r.Found is { } fd)
        {
            if (fd.QtyAffected is < 0 or > 100_000_000) return "Quantity affected has to be between 0 and 100,000,000.";
            if ((fd.DiscoveredBy?.Length ?? 0) > 200 || (fd.PurchaseOrder?.Length ?? 0) > 100 || (fd.WarrantyClaim?.Length ?? 0) > 100 || (fd.RecallNumber?.Length ?? 0) > 100 || (fd.RepairMethod?.Length ?? 0) > 1000)
                return "One of the findings fields is too long.";
            w.DateDiscovered = fd.DateDiscovered; w.DiscoveredBy = Clean(fd.DiscoveredBy); w.PurchaseOrder = Clean(fd.PurchaseOrder); w.QtyAffected = fd.QtyAffected;
            w.WarrantyClaim = Clean(fd.WarrantyClaim); w.RecallNumber = Clean(fd.RecallNumber); w.RepairMethod = Clean(fd.RepairMethod);
        }
        return null;
    }

    /// <summary>"open", "overdue" (open and due before <paramref name="today"/>, the browser's calendar day), or one exact status.</summary>
    private static IQueryable<WorkOrder> ByStatus(IQueryable<WorkOrder> w, string? status, string? today)
    {
        if (status == "open") return w.Where(x => WoStatus.Open.Contains(x.Status));
        if (status == "overdue")
        {
            var day = DateOnly.TryParseExact(today, "yyyy-MM-dd", out var d) ? d : DateOnly.FromDateTime(DateTime.UtcNow);
            return w.Where(x => WoStatus.Open.Contains(x.Status) && x.DueDate != null && x.DueDate < day);
        }
        return string.IsNullOrWhiteSpace(status) ? w : w.Where(x => x.Status == status);
    }

    /// <summary>Newest first, or earliest due first (undated last) when sorting by due date or showing overdue.</summary>
    private static IQueryable<WorkOrder> Sorted(IQueryable<WorkOrder> w, string? sort, string? status) =>
        sort == "due" || status == "overdue"
            ? w.OrderBy(x => x.DueDate == null).ThenBy(x => x.DueDate).ThenByDescending(x => x.CreatedAt)
            : w.OrderByDescending(x => x.CreatedAt);

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>Makes an order the same way the New work order page does (used when an inspection request becomes a work order).</summary>
    public static async Task<(WorkOrder? Order, string? Error)> CreateAsync(TorqdDb db, User me, Guid typeId, string title, Guid? partId, int? quantity, string? notes,
        Guid? workInstructionId, Guid? projectId, string? priority, bool include8D, string? partNumber, DateOnly? dueDate = null, Guid? siteId = null, Guid? assignedUserId = null)
    {
        var type = await db.WorkOrderTypes.FirstOrDefaultAsync(t => t.Id == typeId);
        if (type is null || !type.IsActive) return (null, "Pick a work order type that is turned on.");
        if (projectId is { } pid && !await db.Projects.AnyAsync(p => p.Id == pid && p.Status == ProjectStatus.Open)) projectId = null;
        var (assignee, assignErr) = await AssigneeAsync(db, assignedUserId);
        if (assignErr is not null) return (null, assignErr);
        var w = new WorkOrder { TypeId = type.Id, ProjectId = projectId, CreatedById = me.Id, CreatedByName = me.DisplayName, UpdatedByName = me.DisplayName };
        if (await ApplyAsync(db, w, type, new WoSave(title, partId, null, quantity, notes, false, workInstructionId, null, partNumber, priority, null, null, include8D, DueDate: dueDate, SiteId: siteId), true) is { } err) return (null, err);
        await using var tx = await db.Database.BeginTransactionAsync();
        await NumberAsync(db, w, type);
        db.WorkOrders.Add(w);
        if (assignee is not null) Assign(db, w, assignee);
        await db.SaveChangesAsync();
        await PersistDrawingLinksAsync(db, w, me.DisplayName);
        await FaiPartList.LinkNewOrderAsync(db, w, type.Kind);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return (w, null);
    }

    /// <summary>The person picked in Assign to, or nobody. Blank stays unassigned. Only an active user can be picked.</summary>
    static async Task<(User? User, string? Error)> AssigneeAsync(TorqdDb db, Guid? userId)
    {
        if (userId is null) return (null, null);
        var u = await db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == userId && x.IsActive);
        return u is null ? (null, "Pick an active user.") : (u, null);
    }

    static void Assign(TorqdDb db, WorkOrder w, User u) =>
        db.WorkOrderCrew.Add(new WorkOrderCrew { WorkOrderId = w.Id, UserId = u.Id, UserName = u.DisplayName, How = "assigned" });

    /// <summary>The numbers a picker can put on an order, in the order they are preferred when several match. NAPA PN, NAPA US # and NAPA CA # count as one NAPA number.</summary>
    static readonly (string Key, string Label)[] PickNumbers = [("orNumber", "OR #"), ("napaPn", "NAPA"), ("napaUs", "NAPA"), ("napaCa", "NAPA"), ("nissanVa", "Nissan VA #"), ("dmaPn", "DMA PN"), ("cross", "Cross"), ("jhPn", "JH PN")];

    /// <summary>
    /// The number of the part that matches what was typed, as QualGuard IQ's picker finds it: an exact match first, then a partial one; the part number
    /// first, then the other numbers, the drawing number and the UPC. Null when the part number itself matches or nothing does.
    /// </summary>
    public static object? MatchedNumber(Part p, string? text)
    {
        var t = (text ?? "").Trim().ToLowerInvariant();
        if (t.Length == 0) return null;
        var a = PartNumbers.Read(p.Attributes);
        var all = new List<(string V, string L)> { (p.PartNumber, "") };
        all.AddRange(PickNumbers.Select(n => (a.GetValueOrDefault(n.Key) ?? "", n.Label)));
        all.Add((p.DrawingNumber ?? "", "DWG #")); all.Add((p.Upc ?? "", "UPC"));
        var vals = all.Select(x => (V: x.V.Trim(), x.L)).Where(x => x.V.Length > 0 && x.V != "/").ToList();
        var hit = vals.FirstOrDefault(x => x.V.ToLowerInvariant() == t);
        if (hit.V is null) hit = vals.FirstOrDefault(x => x.V.ToLowerInvariant().Contains(t));
        return hit.V is not null && hit.L.Length > 0 ? new { number = hit.V, label = hit.L } : null;
    }

    static readonly TimeZoneInfo Eastern = FindZone("America/New_York");
    static TimeZoneInfo FindZone(string id) { try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { return TimeZoneInfo.Utc; } }

    /// <summary>
    /// Inspection request numbers still use this QualGuard-style form: prefix, year, then the part number (for example IR-2026-43GM1000PS).
    /// Work order numbers use NumberStem.
    /// </summary>
    public static string NumberBase(string prefix, string? partNumber, DateTime utcNow)
    {
        var year = TimeZoneInfo.ConvertTimeFromUtc(utcNow, Eastern).Year;
        var subject = System.Text.RegularExpressions.Regex.Replace((partNumber ?? "").Trim().ToUpperInvariant(), @"\s+", "");
        var b = subject.Length > 0 ? $"{prefix}-{year}-{subject}" : $"{prefix}-{year}";
        return b.Length > 190 ? b[..190] : b;
    }

    /// <summary>
    /// The stem of an automatic work order number, as Sequfloh makes it: WO-{type prefix}-{line code}{yy}- when the product
    /// line has a code, otherwise WO-{type prefix}-{yy}-. The year is two digits in America/New_York. The next unused 001, 002… is added after the stem.
    /// Existing work order numbers are never changed.
    /// </summary>
    public static string NumberStem(string typePrefix, string? lineCode, DateTime utcNow)
    {
        var year = TimeZoneInfo.ConvertTimeFromUtc(utcNow, Eastern).Year % 100;
        var prefix = typePrefix.Trim();
        var code = (lineCode ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0 || code.Length > 10 || !code.All(char.IsAsciiLetterOrDigit))
            return $"WO-{prefix}-{year:00}-";
        return $"WO-{prefix}-{code}{year:00}-";
    }

    internal static async Task NumberAsync(TorqdDb db, WorkOrder w, WorkOrderType type)
    {
        var lineCode = w.ProductLineId is { } lid
            ? await db.ProductLines.Where(l => l.Id == lid).Select(l => l.NumberCode).FirstOrDefaultAsync()
            : null;
        var stem = NumberStem(type.Prefix, lineCode, DateTime.UtcNow);
        var key = stem.ToUpperInvariant();
        // one number at a time per stem, so two people creating the same kind of order at once don't get the same number
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtext({0}))", [stem]);
        var taken = await db.WorkOrders.Where(x => x.NumberKey.StartsWith(key)).Select(x => x.NumberKey).ToListAsync();
        taken.AddRange(await db.WorkOrderIssuedNumbers.Where(x => x.NumberKey.StartsWith(key)).Select(x => x.NumberKey).ToListAsync());
        var max = taken.Select(n => n.Length > key.Length ? n[key.Length..] : "")
            .Where(s => s.Length > 0 && s.All(char.IsAsciiDigit))
            .Select(s => int.TryParse(s, out var v) ? v : 0)
            .DefaultIfEmpty(0)
            .Max();
        var n = $"{stem}{max + 1:000}";
        w.Number = n; w.NumberKey = n.ToUpperInvariant();
    }


    internal static string? CheckLines(List<WoPartLine>? lines)
    {
        if (lines is null) return null;
        if (lines.Count > 500) return "A parts list can have up to 500 lines.";
        foreach (var (l, i) in lines.Select((l, i) => (l, i + 1)))
        {
            if (Validate.Required(l.PartNumber, $"Line {i}: part number", 100) is { } e) return e;
            if ((l.Description?.Length ?? 0) > 500 || (l.Notes?.Length ?? 0) > 1000) return $"Line {i} is too long.";
            if (l.Quantity <= 0 || l.Quantity > 1_000_000) return $"Line {i}: quantity must be more than zero.";
        }
        return null;
    }

    private static WorkOrderPart Line(Guid woId, int seq, WoPartLine l) => new()
    { WorkOrderId = woId, Seq = seq, PartNumber = l.PartNumber.Trim(), Description = Clean(l.Description), Quantity = l.Quantity, Notes = Clean(l.Notes) };

    private static async Task StartAsync(TorqdDb db, Guid id, User me, string how)
    {
        if (!await db.WorkOrderCrew.AnyAsync(c => c.WorkOrderId == id && c.UserId == me.Id))
            db.WorkOrderCrew.Add(new WorkOrderCrew { WorkOrderId = id, UserId = me.Id, UserName = me.DisplayName, How = how });
        var w = await db.WorkOrders.FirstAsync(x => x.Id == id);
        if (w.Status == WoStatus.New) { w.Status = WoStatus.InWork; w.StartedAt ??= DateTime.UtcNow; }
        await db.SaveChangesAsync();
        await WorkClock.StartAsync(db, me, id, null);
    }

    private static async Task<IResult> Move(TorqdDb db, CurrentUser current, AuditTrail audit, Guid id, string[] from, string verb, Func<WorkOrder, Task> change, string? detail = null)
    {
        var w = await db.WorkOrders.FirstOrDefaultAsync(x => x.Id == id);
        if (w is null) return Results.NotFound();
        if (!from.Contains(w.Status)) return Validate.Problem($"Can't do that while the order is {w.Status.ToLowerInvariant()}.", 409);
        await change(w);
        if (w.Status == WoStatus.Closed) await FaiPartList.CompleteForClosedOrderAsync(db, w);
        w.UpdatedAt = DateTime.UtcNow; w.UpdatedByName = (await current.GetAsync())?.DisplayName;
        await db.SaveChangesAsync();
        await audit.RecordAsync("edit", "work-order", id.ToString(), detail is null ? $"{verb} {w.Number}" : $"{verb} {w.Number}. {detail}");
        return Results.Ok(new { id, status = w.Status });
    }

    private static async Task<IResult> CreateCopy(TorqdDb db, CurrentUser current, AuditTrail audit, WorkOrder src, WorkOrderType type, List<WoPartLine> lines)
    {
        var me = (await current.GetAsync())!;
        var w = new WorkOrder { TypeId = type.Id, ProjectId = src.ProjectId, CreatedById = me.Id, CreatedByName = me.DisplayName, UpdatedByName = me.DisplayName };
        var save = new WoSave(src.Title, src.PartId, src.Customer, src.Quantity, src.Notes, src.SignOffRequired, src.WorkInstructionId, src.ValidationFormId, src.PartNumber, SiteId: src.SiteId);
        if (await ApplyAsync(db, w, type, save, true) is { } err) return Validate.Problem(err);
        await using var tx = await db.Database.BeginTransactionAsync();
        await NumberAsync(db, w, type);
        db.WorkOrders.Add(w);
        for (var i = 0; i < lines.Count; i++) db.WorkOrderParts.Add(Line(w.Id, i + 1, lines[i]));
        await db.SaveChangesAsync();
        await FaiPartList.LinkNewOrderAsync(db, w, type.Kind);
        var links = await db.WorkOrderDrawingLinks.AsNoTracking().Where(l => l.WorkOrderId == src.Id).ToListAsync();
        foreach (var l in links)
            db.WorkOrderDrawingLinks.Add(new WorkOrderDrawingLink { WorkOrderId = w.Id, DrawingId = l.DrawingId, DrawingRevisionId = l.DrawingRevisionId, LinkedByName = me.DisplayName, Method = "manual" });
        await PersistDrawingLinksAsync(db, w, me.DisplayName);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        await audit.RecordAsync("create", "work-order", w.Id.ToString(), $"Duplicated {src.Number} as {w.Number}");
        return Results.Created($"/api/wo/{w.Id}", new { id = w.Id, number = w.Number });
    }

    public static async Task<List<object>> Cards(TorqdDb db, List<WorkOrder> list)
    {
        var ids = list.Select(w => w.Id).ToList();
        var types = await db.WorkOrderTypes.AsNoTracking().ToDictionaryAsync(t => t.Id);
        var lines = await db.ProductLines.AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.Name);
        var crew = (await db.WorkOrderCrew.AsNoTracking().Where(c => ids.Contains(c.WorkOrderId)).OrderBy(c => c.JoinedAt).ToListAsync()).ToLookup(c => c.WorkOrderId);
        var time = (await db.TimeEntries.AsNoTracking().Where(t => t.WorkOrderId != null && ids.Contains(t.WorkOrderId.Value)).ToListAsync()).ToLookup(t => t.WorkOrderId!.Value);
        var crewTime = (await db.CrewSessions.AsNoTracking().Where(c => c.WorkOrderId != null && ids.Contains(c.WorkOrderId.Value)).Select(c => c.WorkOrderId!.Value).ToListAsync()).ToHashSet();
        var siteIds = list.Where(w => w.SiteId != null).Select(w => w.SiteId!.Value).Distinct().ToList();
        var sites = await db.Sites.AsNoTracking().Where(s => siteIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name);
        var withDrawing = (await db.WorkOrderDrawingLinks.AsNoTracking().Where(l => ids.Contains(l.WorkOrderId)).Select(l => l.WorkOrderId).Distinct().ToListAsync()).ToHashSet();
        return list.Select(w =>
        {
            var t = types[w.TypeId];
            var entries = time[w.Id].ToList();
            // What an open FAI order is still missing, so it shows on the list before someone opens it.
            var open = w.Status is WoStatus.New or WoStatus.InWork or WoStatus.OnHold;
            var gaps = new List<string>();
            if (t.Kind == WoKind.Fai && open)
            {
                if (w.DrawingId is null && !withDrawing.Contains(w.Id)) gaps.Add("No drawing linked");
                if (w.ValidationFormId is null) gaps.Add("No validation form picked");
            }
            return (object)new
            {
                w.Id, w.Number, w.Title, w.Status, w.Priority, w.DueDate, w.TypeId, typeName = t.Name, typeColor = t.Color, kind = t.Kind,
                w.PartNumber, w.Customer, w.ProductLineId, lineName = w.ProductLineId is { } l && lines.TryGetValue(l, out var ln) ? ln : null,
                w.SiteId, siteName = w.SiteId is { } sid && sites.TryGetValue(sid, out var sn) ? sn : null,
                w.SignOffRequired, signedOff = w.SignedOffAt != null, w.HoldReason, w.CreatedAt, w.CreatedByName, w.ClosedAt, w.ClosedByName, w.CancelledAt,
                crew = crew[w.Id].Select(c => new { c.UserId, c.UserName }),
                loggedSeconds = (long)entries.Where(e => e.EndedAt != null).Sum(e => (e.EndedAt!.Value - e.StartedAt).TotalSeconds),
                running = entries.Where(e => e.EndedAt == null).Select(e => new { e.UserId, e.UserName, e.StartedAt }),
                hasTime = entries.Count > 0 || crewTime.Contains(w.Id),
                w.ProjectId, faiGaps = gaps,
            };
        }).ToList();
    }

    private static async Task<object> DetailAsync(TorqdDb db, WorkOrder w, CurrentUser current)
    {
        var card = (await Cards(db, [w]))[0];
        var type = await db.WorkOrderTypes.AsNoTracking().FirstAsync(t => t.Id == w.TypeId);
        var parts = await db.WorkOrderParts.AsNoTracking().Where(p => p.WorkOrderId == w.Id).OrderBy(p => p.Seq)
            .Select(p => new { p.Id, p.Seq, p.PartNumber, p.Description, p.Quantity, p.Notes }).ToListAsync();
        var access = await TimeAccess.ForAsync(db, current);
        var timeQ = db.TimeEntries.AsNoTracking().Where(t => t.WorkOrderId == w.Id);
        timeQ = access.Entries(timeQ, null);
        var time = await timeQ.OrderByDescending(t => t.StartedAt)
            .Select(t => new { t.Id, t.UserId, t.UserName, t.StartedAt, t.EndedAt, t.Note, t.Source }).ToListAsync();
        var files = await db.Files.AsNoTracking().Where(f => f.WorkOrderId == w.Id).OrderBy(f => f.NameKey).ToListAsync();
        var wi = w.WorkInstructionId is { } wid ? await db.WorkInstructions.AsNoTracking().Where(x => x.Id == wid)
            .Select(x => new { x.Id, x.Number, x.Title, x.Status,
                revision = db.WorkInstructionRevisions.Where(r => r.WorkInstructionId == x.Id).OrderByDescending(r => r.Seq).Select(r => r.Revision).FirstOrDefault(),
                fileName = db.WorkInstructionRevisions.Where(r => r.WorkInstructionId == x.Id).OrderByDescending(r => r.Seq).Select(r => r.FileName).FirstOrDefault() }).FirstOrDefaultAsync() : null;
        var drawingRows = await (from l in db.WorkOrderDrawingLinks.AsNoTracking().Where(l => l.WorkOrderId == w.Id)
                              join d in db.Drawings.AsNoTracking() on l.DrawingId equals d.Id
                              join r in db.DrawingRevisions.AsNoTracking() on l.DrawingRevisionId equals r.Id into rj
                              from r in rj.DefaultIfEmpty()
                              orderby d.NumberKey
                              select new { id = d.Id, number = d.DrawingNumber, title = d.Title, vendor = d.Vendor, revision = r != null ? r.Revision : null, revisionId = l.DrawingRevisionId, fileName = r != null ? r.FileName : null, status = r != null ? r.Status : null, l.LinkedAt, l.LinkedByName, folderId = d.FolderId }).ToListAsync();
        var folderPaths = await DrawingFolderPathsAsync(db);
        string? PathOf(Guid? folderId) => folderId is { } fid && folderPaths.TryGetValue(fid, out var p) ? p : null;
        var drawings = drawingRows.Select(x =>
        {
            var folderPath = PathOf(x.folderId);
            return new WoLinkedDrawing(x.id, x.number, x.title, x.vendor, x.revision, x.revisionId, x.fileName, x.status, x.LinkedAt, x.LinkedByName, folderPath, DrawingMatch.Label(x.vendor, folderPath, x.title));
        }).ToList();
        // Older FAI orders stored a drawing on the order row before the link table existed; show that if there are no link rows yet.
        if (drawings.Count == 0 && w.DrawingId is { } snapId && w.DrawingNumber is not null)
        {
            var drawingFile = w.DrawingRevisionId is { } drid ? await db.DrawingRevisions.AsNoTracking().Where(r => r.Id == drid).Select(r => new { r.FileName, r.Status }).FirstOrDefaultAsync() : null;
            var snap = await db.Drawings.AsNoTracking().Where(d => d.Id == snapId).Select(d => new { d.Title, d.FolderId, d.Vendor }).FirstOrDefaultAsync();
            var folderPath = PathOf(snap?.FolderId);
            drawings.Add(new WoLinkedDrawing(snapId, w.DrawingNumber, snap?.Title, snap?.Vendor, w.DrawingRevision, w.DrawingRevisionId, drawingFile?.FileName, drawingFile?.Status, w.CreatedAt, w.CreatedByName, folderPath, DrawingMatch.Label(snap?.Vendor, folderPath, snap?.Title)));
        }
        var drawing = drawings.Count == 0 ? null : drawings[0];
        List<PartDrawingPick> partDrawings = [];
        if (w.PartId is { } pid) partDrawings = (await DrawingsForPartsAsync(db, [pid])).GetValueOrDefault(pid) ?? [];
        var blank = w.ValidationFormId is { } vid ? await db.FormTemplates.AsNoTracking().Where(t => t.Id == vid)
            .Select(t => new { t.Id, t.Title, name = db.Files.Where(f => f.Id == t.FileId).Select(f => f.Name).FirstOrDefault(), version = db.Files.Where(f => f.Id == t.FileId).Select(f => f.CurrentVersion).FirstOrDefault() }).FirstOrDefaultAsync() : null;
        var filledRec = blank is null ? null : await db.FilledForms.AsNoTracking().Where(f => f.WorkOrderId == w.Id && f.TemplateId == blank.Id).OrderBy(f => f.CreatedAt).FirstOrDefaultAsync();
        var filled = filledRec is null ? null : files.Where(f => f.Id == filledRec.FileId)
            .Select(f => new { f.Id, filledId = filledRec.Id, filledRec.Status, f.Name, version = f.CurrentVersion, f.UpdatedAt, f.UpdatedByName }).FirstOrDefault();
        return new
        {
            card, typeName = type.Name, kind = type.Kind, typeColor = type.Color,
            w.Id, w.Number, w.Title, w.Status, w.Customer, w.Quantity, w.Notes, w.Priority, w.DueDate, w.SiteId,
            siteName = w.SiteId is { } siteId ? await db.Sites.AsNoTracking().Where(s => s.Id == siteId).Select(s => s.Name).FirstOrDefaultAsync() : null,
            w.Findings, w.WorkCompleted, w.Include8D, w.DateDiscovered, w.DiscoveredBy, w.PurchaseOrder, w.QtyAffected, w.WarrantyClaim, w.RecallNumber, w.RepairMethod, w.PartId, w.PartNumber, w.PartDescription, w.ProductLineId,
            drawing, drawings, partDrawings,
            workInstruction = wi, validationForm = blank, filledForm = filled,
            w.SignOffRequired, w.SignedOffAt, w.SignedOffByName, w.SignOffNote,
            w.HoldReason, w.StartedAt, w.ClosedAt, w.ClosedByName, w.CloseNote, w.CancelledAt, w.CancelledByName, w.CancelReason,
            w.FaiResult, w.FaiDisposition, w.FaiConcessionReason, w.FaiResultNote, w.FaiResultAt, w.FaiResultByName, w.FaiDecisionNote, w.FaiDecidedAt, w.FaiDecidedByName,
            ncr = await db.NcrRecords.AsNoTracking().Where(n => n.SourceId == w.Id && (n.SourceType == NcrRaise.WorkOrder || n.SourceType == NcrRaise.Fai))
                .OrderByDescending(n => n.CreatedAt).Select(n => new { n.Id, n.Number }).FirstOrDefaultAsync(),
            w.CreatedAt, w.CreatedByName, w.UpdatedAt, w.UpdatedByName,
            parts, time, files = files.Select(f => FileEndpoints.FileDto(f)),
            project = w.ProjectId is { } pjid ? await db.Projects.AsNoTracking().Where(p => p.Id == pjid).Select(p => new { p.Id, p.Name, p.Status }).FirstOrDefaultAsync() : null,
        };
    }

    static async Task<IResult> RaiseFromOrder(Guid id, TorqdDb db, CurrentUser current, AuditTrail audit, bool fai)
    {
        var w = await db.WorkOrders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (w is null) return Results.NotFound();
        var kind = await db.WorkOrderTypes.AsNoTracking().Where(t => t.Id == w.TypeId).Select(t => t.Kind).FirstOrDefaultAsync();
        if (fai && kind != WoKind.Fai) return Validate.Problem("This isn't an FAI order.", 409);
        var me = (await current.GetAsync())!;
        var (partId, number, description) = await NcrRaise.PartAsync(db, w.PartId, w.PartNumber, w.PartDescription);
        var foundOn = w.DateDiscovered
            ?? (fai && w.FaiResultAt is { } at ? NcrRaise.LocalDay(at) : NcrRaise.Today());
        var draft = new NcrRaise.Draft(
            partId, number, description, await NcrRaise.DrawingAsync(db, w.Id, partId),
            w.QtyAffected, fai ? NcrRaise.JoinFound([w.FaiResultNote]) : NcrRaise.JoinFound([w.Findings]),
            NcrRaise.Who(w.DiscoveredBy, me.DisplayName), foundOn, w.Id, null);
        var source = fai ? NcrRaise.Fai : NcrRaise.WorkOrder;
        return await NcrRaise.Open(db, current, audit, source, w.Id, draft, "An NCR is already open for this order.");
    }
}

/// <summary>What closing an FAI order does, given the Pass/Fail picked at close. The result on the filled form plays no part.</summary>
public record FaiClosePlan(string? Error, string Result, string Disposition, string? Reason, bool GoesToReview, string Verb, string AuditDetail)
{
    public static FaiClosePlan For(string? result, string? concessionReason, string? note)
    {
        FaiClosePlan Bad(string m) => new(m, "", "", null, false, "", "");
        var pass = string.Equals(result?.Trim(), FaiResults.Pass, StringComparison.OrdinalIgnoreCase);
        var fail = string.Equals(result?.Trim(), FaiResults.Fail, StringComparison.OrdinalIgnoreCase);
        if (!pass && !fail) return Bad("Pick Pass or Fail before closing an FAI work order.");
        var reason = string.IsNullOrWhiteSpace(concessionReason) ? null : concessionReason.Trim();
        if (pass)
        {
            if (reason is not null) return Bad("A concession only goes with a Fail.");
            return new(null, FaiResults.Pass, FaiResults.Pass, null, false, "Closed", "FAI result: Pass");
        }
        if (reason is null)
            return new(null, FaiResults.Fail, FaiResults.PendingReview, null, true, "Sent to FAI engineering review", "FAI result: Fail");
        var allowed = FaiResults.TechConcessionReasons.FirstOrDefault(r => string.Equals(r, reason, StringComparison.OrdinalIgnoreCase));
        if (allowed is null) return Bad("Only paint thickness or hardware code can be passed with a concession at close. Any other failure goes to engineering review.");
        if (string.IsNullOrWhiteSpace(note)) return Bad("Add a note for the concession.");
        return new(null, FaiResults.Fail, FaiResults.PassWithConcession, allowed, false, "Closed with concession",
            $"FAI result: Fail, pass with concession for {allowed}: {note}");
    }
}
