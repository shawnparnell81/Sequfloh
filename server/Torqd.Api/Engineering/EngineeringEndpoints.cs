using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using System.Text;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Files;
using Torqd.Api.Services;

namespace Torqd.Api.Engineering;

public record LineSave(string Name, string? Description, bool IsHidden, string? NumberCode = null);
public record LineOrder(List<Guid> Ids);
/// <summary>Upc left out (null) keeps the part's UPC as it is; an empty string clears it.</summary>
/// <summary>Numbers: the part's other numbers (OR #, NAPA, LINYI PN ...) when edited on the part record; left out, they stay as they are.
/// CustomerIds: the customers the part is for, from the customer list; left out, the part's customers stay as they are.</summary>
public record PartSave(Guid ProductLineId, string PartNumber, string? Description, string? DrawingNumber, string? Customer, string? Notes, string? Upc = null,
    Dictionary<string, string?>? Numbers = null, List<Guid>? CustomerIds = null, List<Guid>? BrandIds = null);
/// <summary>BrandIds on PartSave: the brands the part is under, from the brand list; left out, they stay as they are.</summary>
public record BrandSave(string Name, bool IsHidden);
/// <summary>Add keeps every drawing already linked and attaches this one. Otherwise a part with one drawing has that link replaced.</summary>
public record LinkSet(Guid DrawingId, bool Add = false);
public record LinkScope(Guid? ProductLineId, Guid? DrawingId);
public record LinkPair(Guid PartId, Guid DrawingId);
public record LinkApply(List<LinkPair> Pairs);
public record DeleteAll(string Confirm);
/// <summary>NumberFields: the part-number fields that are this customer's own numbers; left out (null), they stay as they are.</summary>
public record CustomerSave(string Name, bool IsHidden, List<string>? NumberFields = null);

public static class EngineeringEndpoints
{
    /// <summary>A work order number code: letters and digits only, upper case, up to 10 characters; blank is null.</summary>
    static string? CleanLineCode(string? code, out string? cleaned)
    {
        var c = code?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(c)) { cleaned = null; return null; }
        if (c.Length > 10 || !c.All(char.IsAsciiLetterOrDigit)) { cleaned = null; return "A work order number code is up to 10 letters or digits."; }
        cleaned = c; return null;
    }

    static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public static void MapEngineering(this WebApplication app)
    {
        var g = app.MapGroup("/api/eng");
        g.MapAssemblies();
        g.MapEngDocuments();
        app.MapEngDocumentSettings();

        // ---------- Customers and retailers: Admin keeps the list; parts and orders pick from it ----------
        g.MapGet("/customers", async (TorqdDb db) =>
        {
            var list = await db.Customers.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.NameKey)
                .Select(c => new { c.Id, c.Name, c.IsHidden, c.SortOrder, c.NumberFields, parts = db.PartCustomers.Count(k => k.CustomerId == c.Id) }).ToListAsync();
            return Results.Ok(list.Select(c => new { c.Id, c.Name, c.IsHidden, c.SortOrder, numberFields = CustomerNumbers.Keys(c.NumberFields), c.parts }));
        })
            .RequireAny(Permissions.EngView, Permissions.WoView, Permissions.ProjectsView);

        // The part-number fields a customer's own numbers can be in, and the customer each one belongs to by default.
        g.MapGet("/customer-number-fields", () => Results.Ok(PartNumbers.All.Where(d => d.MatchKey).Select(d => new { d.Key, d.Label, customer = d.Customer })))
            .RequireAny(Permissions.EngView);

        g.MapPost("/customers", async (CustomerSave req, TorqdDb db, AuditTrail audit) =>
        {
            if (Validate.Required(req.Name, "Name", 200) is { } err) return Validate.Problem(err);
            if (CustomerNumbers.Check(req.NumberFields) is { } nerr) return Validate.Problem(nerr);
            var key = req.Name.Trim().ToLowerInvariant();
            if (await db.Customers.AnyAsync(c => c.NameKey == key)) return Validate.Problem("That customer is already on the list.", 409);
            var max = await db.Customers.Select(c => (int?)c.SortOrder).MaxAsync() ?? 0;
            var c = new Customer { Name = req.Name.Trim(), NameKey = key, IsHidden = req.IsHidden, SortOrder = max + 1, NumberFields = CustomerNumbers.Write(req.NumberFields is { Count: > 0 } ? req.NumberFields : CustomerNumbers.Defaults(req.Name)) };
            db.Customers.Add(c);
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "customer", c.Id.ToString(), $"Added customer {c.Name}");
            return Results.Created($"/api/eng/customers/{c.Id}", new { id = c.Id });
        }).RequireAny(Permissions.LinesManage);

        g.MapPut("/customers/{id:guid}", async (Guid id, CustomerSave req, TorqdDb db, AuditTrail audit) =>
        {
            var c = await db.Customers.FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            if (Validate.Required(req.Name, "Name", 200) is { } err) return Validate.Problem(err);
            if (CustomerNumbers.Check(req.NumberFields) is { } nerr) return Validate.Problem(nerr);
            var key = req.Name.Trim().ToLowerInvariant();
            if (await db.Customers.AnyAsync(x => x.NameKey == key && x.Id != id)) return Validate.Problem("That customer is already on the list.", 409);
            c.Name = req.Name.Trim(); c.NameKey = key; c.IsHidden = req.IsHidden; c.UpdatedAt = DateTime.UtcNow;
            if (req.NumberFields is not null) c.NumberFields = CustomerNumbers.Write(req.NumberFields);
            await db.SaveChangesAsync();
            // the parts for this customer show the new name
            await PartCustomerNames.RefreshAsync(db, await db.PartCustomers.Where(k => k.CustomerId == id).Select(k => k.PartId).ToListAsync());
            await audit.RecordAsync("edit", "customer", id.ToString(), $"Edited customer {c.Name}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.LinesManage);

        g.MapDelete("/customers/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var c = await db.Customers.FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            // Parts and orders keep the name they were saved with; taking it off the list only stops new picks.
            db.Customers.Remove(c);
            await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "customer", id.ToString(), $"Removed customer {c.Name} from the list");
            return Results.NoContent();
        }).RequireAny(Permissions.LinesManage);

        // ---------- Brands: Admin keeps the list; parts pick from it ----------
        g.MapGet("/brands", async (TorqdDb db) =>
            Results.Ok(await db.Brands.AsNoTracking().OrderBy(b => b.SortOrder).ThenBy(b => b.NameKey)
                .Select(b => new { b.Id, b.Name, b.IsHidden, b.SortOrder, parts = db.PartBrands.Count(k => k.BrandId == b.Id) }).ToListAsync()))
            .RequireAny(Permissions.EngView, Permissions.WoView, Permissions.ProjectsView);

        g.MapPost("/brands", async (BrandSave req, TorqdDb db, AuditTrail audit) =>
        {
            if (Validate.Required(req.Name, "Name", 200) is { } err) return Validate.Problem(err);
            var key = req.Name.Trim().ToLowerInvariant();
            if (await db.Brands.AnyAsync(b => b.NameKey == key)) return Validate.Problem("That brand is already on the list.", 409);
            var max = await db.Brands.Select(b => (int?)b.SortOrder).MaxAsync() ?? 0;
            var b = new Brand { Name = req.Name.Trim(), NameKey = key, IsHidden = req.IsHidden, SortOrder = max + 1 };
            db.Brands.Add(b);
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "brand", b.Id.ToString(), $"Added brand {b.Name}");
            return Results.Created($"/api/eng/brands/{b.Id}", new { id = b.Id });
        }).RequireAny(Permissions.LinesManage);

        g.MapPut("/brands/{id:guid}", async (Guid id, BrandSave req, TorqdDb db, AuditTrail audit) =>
        {
            var b = await db.Brands.FirstOrDefaultAsync(x => x.Id == id);
            if (b is null) return Results.NotFound();
            if (Validate.Required(req.Name, "Name", 200) is { } err) return Validate.Problem(err);
            var key = req.Name.Trim().ToLowerInvariant();
            if (await db.Brands.AnyAsync(x => x.NameKey == key && x.Id != id)) return Validate.Problem("That brand is already on the list.", 409);
            b.Name = req.Name.Trim(); b.NameKey = key; b.IsHidden = req.IsHidden; b.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "brand", id.ToString(), $"Edited brand {b.Name}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.LinesManage);

        g.MapDelete("/brands/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var b = await db.Brands.FirstOrDefaultAsync(x => x.Id == id);
            if (b is null) return Results.NotFound();
            var n = await db.PartBrands.CountAsync(k => k.BrandId == id);
            db.Brands.Remove(b);
            await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "brand", id.ToString(), $"Removed brand {b.Name} from the list{(n > 0 ? $" ({n} parts no longer under it)" : "")}");
            return Results.NoContent();
        }).RequireAny(Permissions.LinesManage);

        // ---------- Product lines ----------
        g.MapGet("/line-names", async (TorqdDb db) =>
            Results.Ok(await db.ProductLines.AsNoTracking().Where(l => !l.IsHidden).OrderBy(l => l.SortOrder).ThenBy(l => l.NameKey)
                .Select(l => new { l.Id, l.Name }).ToListAsync())).RequireAny();

        g.MapGet("/lines", async (TorqdDb db) =>
        {
            var lines = await db.ProductLines.AsNoTracking().OrderBy(l => l.SortOrder).ThenBy(l => l.NameKey)
                .Select(l => new
                {
                    l.Id, l.Name, l.Description, l.NumberCode, l.IsHidden, l.SortOrder,
                    parts = db.Parts.Count(p => p.ProductLineId == l.Id),
                    noDrawing = db.Parts.Count(p => p.ProductLineId == l.Id && !db.PartDrawingLinks.Any(k => k.PartId == p.Id)),
                }).ToListAsync();
            return Results.Ok(lines);
        }).RequireAny(Permissions.EngView);

        g.MapPost("/lines", async (LineSave req, TorqdDb db, AuditTrail audit) =>
        {
            if (Validate.Required(req.Name, "Name", 120) is { } err) return Validate.Problem(err);
            if (CleanLineCode(req.NumberCode, out var numberCode) is { } codeErr) return Validate.Problem(codeErr);
            var key = req.Name.Trim().ToLowerInvariant();
            if (await db.ProductLines.AnyAsync(l => l.NameKey == key)) return Validate.Problem("A product line with that name already exists.", 409);
            var max = await db.ProductLines.Select(l => (int?)l.SortOrder).MaxAsync() ?? 0;
            var line = new ProductLine { Name = req.Name.Trim(), NameKey = key, Description = Clean(req.Description), NumberCode = numberCode, IsHidden = req.IsHidden, SortOrder = max + 1 };
            db.ProductLines.Add(line);
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "product-line", line.Id.ToString(), $"Added product line {line.Name}");
            return Results.Created($"/api/eng/lines/{line.Id}", new { id = line.Id });
        }).RequireAny(Permissions.LinesManage);

        g.MapPut("/lines/{id:guid}", async (Guid id, LineSave req, TorqdDb db, AuditTrail audit) =>
        {
            var line = await db.ProductLines.FirstOrDefaultAsync(l => l.Id == id);
            if (line is null) return Results.NotFound();
            if (Validate.Required(req.Name, "Name", 120) is { } err) return Validate.Problem(err);
            var key = req.Name.Trim().ToLowerInvariant();
            if (await db.ProductLines.AnyAsync(l => l.NameKey == key && l.Id != id)) return Validate.Problem("A product line with that name already exists.", 409);
            line.Name = req.Name.Trim(); line.NameKey = key; line.Description = Clean(req.Description); line.IsHidden = req.IsHidden; line.UpdatedAt = DateTime.UtcNow;
            // NumberCode left out keeps the code as it is; an empty string clears it. Nothing is invented.
            if (req.NumberCode is not null)
            {
                if (CleanLineCode(req.NumberCode, out var numberCode) is { } codeErr) return Validate.Problem(codeErr);
                line.NumberCode = numberCode;
            }
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "product-line", id.ToString(), $"Edited product line {line.Name}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.LinesManage);

        g.MapPut("/lines/order", async (LineOrder req, TorqdDb db) =>
        {
            var lines = await db.ProductLines.ToListAsync();
            for (var i = 0; i < req.Ids.Count; i++)
                if (lines.FirstOrDefault(l => l.Id == req.Ids[i]) is { } l) l.SortOrder = i + 1;
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAny(Permissions.LinesManage);

        g.MapDelete("/lines/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var line = await db.ProductLines.FirstOrDefaultAsync(l => l.Id == id);
            if (line is null) return Results.NotFound();
            if (await db.Parts.AnyAsync(p => p.ProductLineId == id)) return Validate.Problem("This line still has parts. Move or delete them first.", 409);
            db.ProductLines.Remove(line);
            await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "product-line", id.ToString(), $"Deleted product line {line.Name}");
            return Results.NoContent();
        }).RequireAny(Permissions.LinesManage);

        // ---------- Parts ----------
        g.MapGet("/parts", async (Guid? lineId, Guid? customerId, Guid? brandId, string? q, string? filter, int? take, TorqdDb db) =>
        {
            var parts = db.Parts.AsNoTracking().AsQueryable();
            if (lineId is { } l) parts = parts.Where(p => p.ProductLineId == l);
            if (customerId is { } cu) parts = parts.Where(p => db.PartCustomers.Any(k => k.PartId == p.Id && k.CustomerId == cu));
            if (brandId is { } br) parts = parts.Where(p => db.PartBrands.Any(k => k.PartId == p.Id && k.BrandId == br));
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{SystemEndpoints.EscapeLike(q.Trim())}%";
                parts = parts.Where(p => EF.Functions.ILike(p.PartNumber, like, "\\") || EF.Functions.ILike(p.Description ?? "", like, "\\")
                    || EF.Functions.ILike(p.DrawingNumber ?? "", like, "\\") || EF.Functions.ILike(p.Customer ?? "", like, "\\") || EF.Functions.ILike(p.Upc ?? "", like, "\\") || EF.Functions.ILike(p.Attributes ?? "", like, "\\"));
            }
            var since = DateTime.UtcNow.AddDays(-7);
            var counts = new
            {
                all = await parts.CountAsync(),
                noDrawing = await parts.CountAsync(p => !db.PartDrawingLinks.Any(k => k.PartId == p.Id)),
                linked = await parts.CountAsync(p => db.PartDrawingLinks.Any(k => k.PartId == p.Id)),
                recent = await parts.CountAsync(p => p.UpdatedAt >= since),
            };
            parts = filter switch
            {
                "noDrawing" => parts.Where(p => !db.PartDrawingLinks.Any(k => k.PartId == p.Id)),
                "linked" => parts.Where(p => db.PartDrawingLinks.Any(k => k.PartId == p.Id)),
                "recent" => parts.Where(p => p.UpdatedAt >= since),
                _ => parts,
            };
            // A part can have several drawings (from the source data): the row shows the first by number and how many there are.
            var rows = await (from p in parts
                              let d = (from k in db.PartDrawingLinks where k.PartId == p.Id join dd in db.Drawings on k.DrawingId equals dd.Id orderby dd.NumberKey select dd).FirstOrDefault()
                              orderby p.PartKey
                              select new
                              {
                                  p.Id, p.ProductLineId, p.PartNumber, p.Description, p.DrawingNumber, p.Customer, p.Upc, p.Notes, p.UpdatedAt, p.UpdatedByName,
                                  drawings = db.PartDrawingLinks.Count(k => k.PartId == p.Id),
                                  brands = (from k in db.PartBrands where k.PartId == p.Id join b in db.Brands on k.BrandId equals b.Id orderby b.SortOrder, b.NameKey select b.Name).ToList(),
                                  drawing = d == null ? null : new
                                  {
                                      d.Id, d.DrawingNumber, d.Title,
                                      revision = db.DrawingRevisions.Where(r => r.DrawingId == d.Id).OrderByDescending(r => r.Seq).Select(r => r.Revision).FirstOrDefault(),
                                      status = db.DrawingRevisions.Where(r => r.DrawingId == d.Id).OrderByDescending(r => r.Seq).Select(r => r.Status).FirstOrDefault(),
                                  },
                              }).Take(Math.Clamp(take ?? 2000, 1, 100_000)).ToListAsync();
            return Results.Ok(new { counts, rows });
        }).RequireAny(Permissions.EngView);

        g.MapGet("/parts/{id:guid}", async (Guid id, TorqdDb db) =>
        {
            var p = await db.Parts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            var line = await db.ProductLines.AsNoTracking().FirstAsync(l => l.Id == p.ProductLineId);
            var links = await (from k in db.PartDrawingLinks.AsNoTracking().Where(k => k.PartId == id)
                               join d in db.Drawings.AsNoTracking() on k.DrawingId equals d.Id
                               orderby d.NumberKey
                               select new { k, d }).ToListAsync();
            var folderPaths = await Torqd.Api.Work.WorkOrderEndpoints.DrawingFolderPathsAsync(db);
            var drawings = new List<object>();
            foreach (var x in links)
            {
                var rev = await db.DrawingRevisions.AsNoTracking().Where(r => r.DrawingId == x.d.Id).OrderByDescending(r => r.Seq).FirstOrDefaultAsync();
                var folderPath = x.d.FolderId is { } fid && folderPaths.TryGetValue(fid, out var path) ? path : null;
                drawings.Add(new
                {
                    x.d.Id, x.d.DrawingNumber, x.d.Title, x.d.Vendor, revision = rev?.Revision, status = rev?.Status, revisionId = rev?.Id, fileName = rev?.FileName,
                    folderPath, source = DrawingMatch.Label(x.d.Vendor, folderPath, x.d.Title),
                    x.k.LinkedAt, x.k.LinkedByName, x.k.Method,
                });
            }
            return Results.Ok(new
            {
                p.Id, p.ProductLineId, lineName = line.Name, p.PartNumber, p.Description, p.DrawingNumber, p.Customer, p.Upc, p.Notes,
                numbers = PartNumbers.View(p.Attributes),
                customers = await (from k in db.PartCustomers.AsNoTracking().Where(k => k.PartId == p.Id) join c in db.Customers.AsNoTracking() on k.CustomerId equals c.Id
                                   orderby c.SortOrder, c.NameKey select new { c.Id, c.Name }).ToListAsync(),
                brands = await (from k in db.PartBrands.AsNoTracking().Where(k => k.PartId == p.Id) join b in db.Brands.AsNoTracking() on k.BrandId equals b.Id
                                orderby b.SortOrder, b.NameKey select new { b.Id, b.Name }).ToListAsync(),
                // the fields shown when editing: those that apply to the part's line, and any the part already has
                numberFields = PartNumbers.All.Where(d => PartNumbers.AppliesTo(d, line.Name) || PartNumbers.Read(p.Attributes).ContainsKey(d.Key)).Select(d => new { d.Key, d.Label, d.Max }),
                p.CreatedAt, p.CreatedByName, p.UpdatedAt, p.UpdatedByName, drawing = drawings.FirstOrDefault(), drawings,
                assembly = await AssemblyEndpoints.ForPart(db, p.Id, line.Name),
            });
        }).RequireAny(Permissions.EngView);

        g.MapPost("/parts", async (PartSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            if (await CheckPart(req, null, db) is { } bad) return bad;
            var me = await current.GetAsync();
            var p = new Part { CreatedByName = me?.DisplayName };
            req = await TypedCustomerAsync(db, req, null);
            Apply(p, req, me?.DisplayName);
            db.Parts.Add(p);
            await db.SaveChangesAsync();
            var cust = await SetCustomersAsync(db, p, req.CustomerIds, me?.DisplayName);
            cust += await SetBrandsAsync(db, p, req.BrandIds, me?.DisplayName);
            await audit.RecordAsync("create", "part", p.Id.ToString(), $"Added part {p.PartNumber}{cust}");
            return Results.Created($"/api/eng/parts/{p.Id}", new { id = p.Id });
        }).RequireAny(Permissions.PartsEdit);

        g.MapPut("/parts/{id:guid}", async (Guid id, PartSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var p = await db.Parts.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (await CheckPart(req, id, db) is { } bad) return bad;
            var by = (await current.GetAsync())?.DisplayName;
            req = await TypedCustomerAsync(db, req, id);
            Apply(p, req, by);
            await db.SaveChangesAsync();
            var cust = await SetCustomersAsync(db, p, req.CustomerIds, by);
            cust += await SetBrandsAsync(db, p, req.BrandIds, by);
            await audit.RecordAsync("edit", "part", id.ToString(), $"Edited part {p.PartNumber}{cust}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.PartsEdit);

        g.MapDelete("/parts/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var p = await db.Parts.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            db.Parts.Remove(p);
            await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "part", id.ToString(), $"Deleted part {p.PartNumber}");
            return Results.NoContent();
        }).RequireAny(Permissions.PartsDelete);

        // Delete all parts in one line. The person types the line name to confirm.
        g.MapPost("/lines/{id:guid}/delete-parts", async (Guid id, DeleteAll req, TorqdDb db, AuditTrail audit) =>
        {
            var line = await db.ProductLines.FirstOrDefaultAsync(l => l.Id == id);
            if (line is null) return Results.NotFound();
            if (!string.Equals((req.Confirm ?? "").Trim(), line.Name, StringComparison.Ordinal)) return Validate.Problem($"Type {line.Name} exactly to confirm.");
            var n = await db.Parts.Where(p => p.ProductLineId == id).ExecuteDeleteAsync();
            await audit.RecordAsync("delete", "product-line", id.ToString(), $"Deleted all {n} parts in {line.Name}");
            return Results.Ok(new { deleted = n });
        }).RequireAny(Permissions.PartsDelete);

        // ---------- Import a parts file: preview first, save only when confirmed ----------
        // One line: the file's first sheet goes into the picked line. Every tab: each tab goes into the product line with the same name
        // (spaces and case ignored), as QualGuard IQ did; a tab with no such line is added as a new line only when addLines is on, otherwise skipped.
        g.MapPost("/parts/import", async (HttpRequest request, TorqdDb db, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) return Validate.Problem("Send the parts file as a form upload.");
            var form = await request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file");
            if (file is null) return Validate.Problem("Choose an Excel or CSV file.");
            var allTabs = form["allTabs"] == "true";
            var addLines = form["addLines"] == "true";
            var confirm = form["confirm"] == "true";
            Guid? pickedLine = Guid.TryParse(form["lineId"], out var lid) ? lid : null;
            if (!allTabs && (pickedLine is null || !await db.ProductLines.AnyAsync(l => l.Id == pickedLine, ct))) return Validate.Problem("Pick the product line to import into.");
            if (addLines && !await current.HasAsync(Permissions.LinesManage)) return Validate.Problem("Adding product lines needs the Manage product lines permission. Ask an Admin, or untick Add the missing product lines.", 403);
            // The customer picked for this file: every part in it is for that customer. A part already in the Part Master gets the customer added; nothing else on it changes.
            Guid? pickedCustomer = Guid.TryParse(form["customerId"], out var cid) ? cid : null;
            if (pickedCustomer is { } pc0 && !await db.Customers.AnyAsync(c => c.Id == pc0, ct)) return Validate.Problem("That customer is no longer on the customer list. Pick again.");
            var canAddCustomers = await current.HasAsync(Permissions.LinesManage);
            // The brand picked for this file, the same way: every part in it is under that brand (added to parts already there).
            Guid? pickedBrand = Guid.TryParse(form["brandId"], out var bid) ? bid : null;
            if (pickedBrand is { } pb0 && !await db.Brands.AnyAsync(b => b.Id == pb0, ct)) return Validate.Problem("That brand is no longer on the brand list. Pick again.");
            List<PartsImport.Sheet> sheets;
            try { await using var s = file.OpenReadStream(); var ms = new MemoryStream(); await s.CopyToAsync(ms, ct); ms.Position = 0; sheets = PartsImport.ReadSheets(ms, file.FileName, allTabs); }
            catch (InvalidDataException e) { return Validate.Problem(e.Message); }
            catch { return Validate.Problem("That file couldn't be read. Save it as .xlsx or .csv and try again."); }

            var lines = await db.ProductLines.AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.Name, ct);
            var byKey = lines.GroupBy(l => PartsImport.LineKey(l.Value)).ToDictionary(g => g.Key, g => g.First().Key);
            var existingParts = await db.Parts.AsNoTracking().Select(p => new { p.Id, p.PartKey, p.ProductLineId }).ToListAsync(ct);
            var existing = existingParts.ToDictionary(p => p.PartKey, p => p.ProductLineId);
            var existingId = existingParts.ToDictionary(p => p.PartKey, p => p.Id);
            var custList = await db.Customers.AsNoTracking().ToListAsync(ct);
            var custByKey = custList.ToDictionary(c => c.NameKey, c => c.Id);
            var custName = custList.ToDictionary(c => c.Id, c => c.Name);
            // a filled-in customer number tags the part to every customer that has that number field on the customer list
            var custByField = custList.SelectMany(c => CustomerNumbers.Keys(c.NumberFields).Select(k => (k, c.Id))).ToLookup(x => x.k, x => x.Id);
            var notOnList = new Dictionary<string, (HashSet<string> Fields, HashSet<string> Parts)>(); // offered customer name -> number fields, part keys
            var newCustomers = new Dictionary<string, Customer>();
            var brandList = await db.Brands.AsNoTracking().ToListAsync(ct);
            var brandByKey = brandList.ToDictionary(b => b.NameKey, b => b.Id);
            var brandName = brandList.ToDictionary(b => b.Id, b => b.Name);
            var newBrands = new Dictionary<string, Brand>();
            var linkedB = (await db.PartBrands.AsNoTracking().Select(k => new { k.PartId, k.BrandId }).ToListAsync(ct)).ToHashSet();
            var brandAdds = new Dictionary<string, HashSet<Guid>>(); // part key -> brands to add (new or existing parts)
            var linked = (await db.PartCustomers.AsNoTracking().Select(k => new { k.PartId, k.CustomerId }).ToListAsync(ct)).ToHashSet();
            var custAdds = new Dictionary<string, HashSet<Guid>>(); // part key -> customers to add (new or existing parts)
            var custAddRows = 0;
            var me = (await current.GetAsync())?.DisplayName;
            var seen = new HashSet<string>();
            var rows = new List<object>();
            var tabs = new List<object>();
            var toAdd = new List<Part>();
            var newLines = new Dictionary<string, ProductLine>();
            Dictionary<string, string>? firstHeaders = null; List<string>? firstMissing = null; List<string>? firstUnused = null;
            var total = 0;
            foreach (var sheet in sheets)
            {
                // the product line this sheet goes into
                Guid lineId; string lineName; var isNew = false;
                if (!allTabs) { lineId = pickedLine!.Value; lineName = lines[lineId]; }
                else
                {
                    var key = PartsImport.LineKey(sheet.Name);
                    if (key.Length == 0) { tabs.Add(new { tab = sheet.Name, line = (string?)null, isNew = false, skipped = "The tab has no name to match a product line." }); continue; }
                    if (byKey.TryGetValue(key, out var found)) { lineId = found; lineName = lines[found]; }
                    else if (newLines.TryGetValue(key, out var made)) { lineId = made.Id; lineName = made.Name; isNew = true; }
                    else if (addLines)
                    {
                        var name = string.Join(' ', sheet.Name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                        if (name.Length > 120) { tabs.Add(new { tab = sheet.Name, line = (string?)null, isNew = false, skipped = "The tab name is too long for a product line name." }); continue; }
                        var nl = new ProductLine { Name = name, NameKey = name.ToLowerInvariant() };
                        newLines[key] = nl; lineId = nl.Id; lineName = name; isNew = true;
                    }
                    else { tabs.Add(new { tab = sheet.Name, line = (string?)null, isNew = false, skipped = $"No product line is named {sheet.Name.Trim()}. Tick Add the missing product lines, or add it in Product lines first." }); continue; }
                }
                var table = sheet.Table;
                var (headerRow, cols, headers) = PartsImport.Detect(table, PartsImport.IsCsa(lineName));
                var missing = PartsImport.Fields.Where(f => !f.Key.StartsWith("n:") && !cols.ContainsKey(f.Key)).Select(f => f.Label).ToList();
                var unused = PartsImport.Unused(table, headerRow, cols);
                if (!allTabs && headerRow < 0) return Validate.Problem("No Part number column was found in the first 10 rows.");
                if (headerRow < 0) { tabs.Add(new { tab = sheet.Name, line = lineName, isNew, skipped = "No Part number column was found in the first 10 rows. Name the column Part Number (or Part #, Part No, P/N or PN)." }); if (isNew) newLines.Remove(PartsImport.LineKey(sheet.Name)); continue; }
                firstHeaders ??= headers; firstMissing ??= missing; firstUnused ??= unused;
                string Cell(List<string> r, string key) => cols.TryGetValue(key, out var c) && c < r.Count ? r[c].Trim() : "";
                int add = 0, skip = 0, bad = 0;
                for (var i = headerRow + 1; i < table.Rows.Count && total < (allTabs ? PartsImport.MaxRowsAllTabs : PartsImport.MaxRows); i++)
                {
                    var r = table.Rows[i];
                    if (r.All(string.IsNullOrWhiteSpace)) continue;
                    total++;
                    var pn = Cell(r, "partNumber");
                    var upc = Cell(r, "upc"); if (PartsImport.IsBlank(upc)) upc = "";
                    var numbers = PartNumbers.All.ToDictionary(a => a.Key, a => Cell(r, "n:" + a.Key));
                    // a row with no part number but a Nissan number is that Nissan number (Shawn, 11/30/2026); no other column stands in
                    var pnFromNissan = PartsImport.IsBlank(pn) && !PartsImport.IsBlank(numbers["nissanVa"]);
                    if (pnFromNissan) pn = numbers["nissanVa"];
                    var row = new { row = i + 1, partNumber = pn, description = Cell(r, "description"), drawingNumber = Cell(r, "drawingNumber"), upc, customer = Cell(r, "customer"), notes = Cell(r, "notes") };
                    string outcome = "add", message = "";
                    var key = pn.ToLowerInvariant();
                    // the row's customers: the one picked for the file, and the one in the sheet's Customer column when it has one
                    var rowCust = new List<Guid>(); string? custNote = null;
                    if (pickedCustomer is { } pcu) rowCust.Add(pcu);
                    var sheetCust = string.Join(' ', row.customer.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                    if (sheetCust.Length > 0 && sheetCust.Length <= 200)
                    {
                        var ck = sheetCust.ToLowerInvariant();
                        if (custByKey.TryGetValue(ck, out var known)) rowCust.Add(known);
                        else if (newCustomers.TryGetValue(ck, out var madeC)) rowCust.Add(madeC.Id);
                        else if (canAddCustomers)
                        {
                            var nc = new Customer { Name = sheetCust, NameKey = ck };
                            newCustomers[ck] = nc; custName[nc.Id] = nc.Name; rowCust.Add(nc.Id);
                        }
                        else custNote = $"Customer {sheetCust} isn't on the customer list, so the part isn't tagged to it.";
                    }
                    foreach (var d in PartNumbers.All.Where(d => d.MatchKey && !PartsImport.IsBlank(numbers[d.Key])))
                    {
                        if (custByField[d.Key].Any()) rowCust.AddRange(custByField[d.Key]);
                        else if (d.Customer is { } offer && !custByKey.ContainsKey(offer.ToLowerInvariant()) && !PartsImport.IsBlank(pn))
                        {
                            if (!notOnList.TryGetValue(offer, out var nl0)) notOnList[offer] = nl0 = ([], []);
                            nl0.Fields.Add(d.Label); nl0.Parts.Add(key);
                            var note = $"{offer} isn't on the customer list, so its {d.Label} doesn't tag the part.";
                            custNote = custNote is null ? note : custNote.Contains(note) ? custNote : $"{custNote} {note}";
                        }
                    }
                    rowCust = rowCust.Distinct().ToList();
                    // the row's brands: the one picked for the file, and the one in the sheet's Brand column (added to the list only with Manage product lines)
                    var rowBrand = new List<Guid>();
                    if (pickedBrand is { } pbr) rowBrand.Add(pbr);
                    var sheetBrand = string.Join(' ', Cell(r, "brand").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                    if (sheetBrand.Length > 200) sheetBrand = "";
                    if (!PartsImport.IsBlank(sheetBrand))
                    {
                        var bk = sheetBrand.ToLowerInvariant();
                        if (brandByKey.TryGetValue(bk, out var knownB)) rowBrand.Add(knownB);
                        else if (newBrands.TryGetValue(bk, out var madeB)) rowBrand.Add(madeB.Id);
                        else if (canAddCustomers)
                        {
                            var nb = new Brand { Name = sheetBrand, NameKey = bk };
                            newBrands[bk] = nb; brandName[nb.Id] = nb.Name; rowBrand.Add(nb.Id);
                        }
                        else
                        {
                            var note = $"Brand {sheetBrand} isn't on the brand list, so the part isn't tagged to it. Ask an Admin to add it under Admin > Brands.";
                            custNote = custNote is null ? note : $"{custNote} {note}";
                        }
                    }
                    rowBrand = rowBrand.Distinct().ToList();
                    if (PartsImport.IsBlank(pn)) { outcome = "invalid"; message = pn.Length == 0 ? "No part number." : $"\"{pn}\" is not a part number."; }
                    else if (pn.Length > 100 || row.description.Length > 500 || row.drawingNumber.Length > 100 || row.customer.Length > 200 || row.notes.Length > 2000 || upc.Length > 14
                        || PartNumbers.All.Any(d => numbers[d.Key].Length > d.Max)) { outcome = "invalid"; message = upc.Length > 14 ? $"UPC \"{upc}\" is longer than 14 characters, so the row isn't imported. Correct or clear the UPC cell and import again." : "A value is too long."; }
                    else if (existing.TryGetValue(key, out var inLine))
                    {
                        var toLink = rowCust.Where(c => !linked.Contains(new { PartId = existingId[key], CustomerId = c }) && !(custAdds.TryGetValue(key, out var q0) && q0.Contains(c))).ToList();
                        var toLinkB = rowBrand.Where(b => !linkedB.Contains(new { PartId = existingId[key], BrandId = b }) && !(brandAdds.TryGetValue(key, out var qb) && qb.Contains(b))).ToList();
                        if (toLink.Count > 0 || toLinkB.Count > 0)
                        {
                            var adds = new List<string>();
                            if (toLink.Count > 0) adds.Add($"customer {string.Join(", ", toLink.Select(c => custName[c]))}");
                            if (toLinkB.Count > 0) adds.Add($"brand {string.Join(", ", toLinkB.Select(b => brandName[b]))}");
                            outcome = "customer"; message = $"Already in the Part Master ({lines.GetValueOrDefault(inLine)}). Adds {string.Join(" and ", adds)}; nothing else on the part changes.";
                            if (toLink.Count > 0) { if (!custAdds.TryGetValue(key, out var set0)) custAdds[key] = set0 = []; set0.UnionWith(toLink); }
                            if (toLinkB.Count > 0) { if (!brandAdds.TryGetValue(key, out var setB)) brandAdds[key] = setB = []; setB.UnionWith(toLinkB); }
                            custAddRows++;
                        }
                        else { outcome = "skip"; message = $"Already in the Part Master ({lines.GetValueOrDefault(inLine)}). Left as it is."; }
                    }
                    else if (!seen.Add(key))
                    {
                        outcome = "skip"; message = "Listed more than once in this file. The first row is used.";
                        var more = rowCust.Where(c => !(custAdds.TryGetValue(key, out var q1) && q1.Contains(c))).ToList();
                        if (more.Count > 0 && custAdds.ContainsKey(key)) { custAdds[key].UnionWith(more); message += $" Its customer {string.Join(", ", more.Select(c => custName[c]))} is added to the part."; }
                        var moreB = rowBrand.Where(b => !(brandAdds.TryGetValue(key, out var qb1) && qb1.Contains(b))).ToList();
                        if (moreB.Count > 0 && brandAdds.ContainsKey(key)) { brandAdds[key].UnionWith(moreB); message += $" Its brand {string.Join(", ", moreB.Select(b => brandName[b]))} is added to the part."; }
                    }
                    if (outcome == "add" && rowCust.Count > 0) custAdds[key] = [.. rowCust];
                    if (outcome == "add" && rowBrand.Count > 0) brandAdds[key] = [.. rowBrand];
                    if (pnFromNissan && outcome is "add" or "customer") custNote = custNote is null ? "Part number is the Nissan VA # (the Part Number cell is blank)." : $"Part number is the Nissan VA # (the Part Number cell is blank). {custNote}";
                    if (custNote is not null && outcome is "add" or "customer") message = message.Length == 0 ? custNote : $"{message} {custNote}";
                    if (outcome == "add") add++; else if (outcome is "skip" or "customer") skip++; else bad++;
                    rows.Add(new { tab = allTabs ? sheet.Name : null, line = lineName, row.row, row.partNumber, row.description, row.drawingNumber, row.upc, row.customer, outcome, message,
                        customers = outcome == "invalid" ? [] : rowCust.Select(c => custName[c]).ToList(),
                        brands = outcome == "invalid" ? [] : rowBrand.Select(b => brandName[b]).ToList() });
                    if (outcome == "add")
                        toAdd.Add(new Part
                        {
                            ProductLineId = lineId, PartNumber = pn, PartKey = key, Description = Clean(row.description), DrawingNumber = Clean(row.drawingNumber),
                            Upc = Clean(upc), Customer = Clean(row.customer), Notes = Clean(row.notes), Attributes = PartNumbers.Write(numbers), CreatedByName = me, UpdatedByName = me,
                        });
                }
                tabs.Add(new { tab = sheet.Name, line = lineName, isNew, skipped = (string?)null, add, skip, invalid = bad, headers, missing, unused });
            }
            // the reason for each tab goes with the refusal, so the screen can list them
            if (allTabs && firstHeaders is null)
                return Results.Json(new { error = tabs.Count == 0 ? "No tab of the workbook has rows." : "No tab could be imported. See the reasons listed.", allTabs, tabs }, statusCode: 400);
            // a new line that ends up with no parts to add is not made
            var usedLines = toAdd.Select(p => p.ProductLineId).ToHashSet();
            var linesToAdd = newLines.Values.Where(l => usedLines.Contains(l.Id)).ToList();
            // customers that end up used by no part are not added to the list
            var usedCust = custAdds.Values.SelectMany(v => v).ToHashSet();
            var customersToAdd = newCustomers.Values.Where(c => usedCust.Contains(c.Id)).ToList();
            if (confirm && custAdds.Count > 0)
            {
                var corder = await db.Customers.Select(c => (int?)c.SortOrder).MaxAsync(ct) ?? 0;
                foreach (var c in customersToAdd) { c.SortOrder = ++corder; db.Customers.Add(c); }
                if (customersToAdd.Count > 0) await db.SaveChangesAsync(ct);
                foreach (var c in customersToAdd) await audit.RecordAsync("create", "customer", c.Id.ToString(), $"Added customer {c.Name} from {file.FileName}");
            }
            var usedBrands = brandAdds.Values.SelectMany(v => v).ToHashSet();
            var brandsToAdd = newBrands.Values.Where(b => usedBrands.Contains(b.Id)).ToList();
            if (confirm && brandsToAdd.Count > 0)
            {
                var border = await db.Brands.Select(b => (int?)b.SortOrder).MaxAsync(ct) ?? 0;
                foreach (var b in brandsToAdd) { b.SortOrder = ++border; db.Brands.Add(b); }
                await db.SaveChangesAsync(ct);
                foreach (var b in brandsToAdd) await audit.RecordAsync("create", "brand", b.Id.ToString(), $"Added brand {b.Name} from {file.FileName}");
            }
            if (confirm && (toAdd.Count > 0 || custAdds.Count > 0 || brandAdds.Count > 0))
            {
                var order = await db.ProductLines.Select(l => (int?)l.SortOrder).MaxAsync(ct) ?? 0;
                foreach (var l in linesToAdd) { l.SortOrder = ++order; db.ProductLines.Add(l); }
                db.Parts.AddRange(toAdd);
                await db.SaveChangesAsync(ct);
                foreach (var l in linesToAdd) await audit.RecordAsync("create", "product-line", l.Id.ToString(), $"Added product line {l.Name} from the tab in {file.FileName}");
                foreach (var g2 in toAdd.GroupBy(p => p.ProductLineId))
                    await audit.RecordAsync("create", "product-line", g2.Key.ToString(), $"Imported {g2.Count()} parts into {lines.GetValueOrDefault(g2.Key) ?? linesToAdd.First(l => l.Id == g2.Key).Name} from {file.FileName}");
                if (custAdds.Count > 0)
                {
                    var ids = toAdd.ToDictionary(p => p.PartKey, p => p.Id);
                    foreach (var (k, v) in existingId) ids.TryAdd(k, v);
                    var links = custAdds.SelectMany(x => x.Value.Select(c => new PartCustomer { PartId = ids[x.Key], CustomerId = c, AddedByName = me })).ToList();
                    db.PartCustomers.AddRange(links);
                    await db.SaveChangesAsync(ct);
                    await PartCustomerNames.RefreshAsync(db, links.Select(l => l.PartId).Distinct().ToList(), ct);
                    foreach (var g3 in links.GroupBy(l => l.CustomerId))
                        await audit.RecordAsync("edit", "customer", g3.Key.ToString(), $"Tagged {g3.Count()} parts to customer {custName[g3.Key]} from {file.FileName}");
                }
                if (brandAdds.Count > 0)
                {
                    var ids = toAdd.ToDictionary(p => p.PartKey, p => p.Id);
                    foreach (var (k, v) in existingId) ids.TryAdd(k, v);
                    var links = brandAdds.SelectMany(x => x.Value.Select(b => new PartBrand { PartId = ids[x.Key], BrandId = b, AddedByName = me })).ToList();
                    db.PartBrands.AddRange(links);
                    await db.SaveChangesAsync(ct);
                    foreach (var g4 in links.GroupBy(l => l.BrandId))
                        await audit.RecordAsync("edit", "brand", g4.Key.ToString(), $"Tagged {g4.Count()} parts to brand {brandName[g4.Key]} from {file.FileName}");
                }
            }
            return Results.Ok(new
            {
                saved = confirm, added = toAdd.Count, customerAdds = custAddRows, newCustomers = customersToAdd.Select(c => c.Name),
                customerTags = custAdds.SelectMany(x => x.Value).GroupBy(c => c).Select(g => new { customer = custName[g.Key], parts = g.Count() }).OrderBy(x => x.customer),
                brandTags = brandAdds.SelectMany(x => x.Value).GroupBy(b => b).Select(g => new { brand = brandName[g.Key], parts = g.Count() }).OrderBy(x => x.brand),
                newBrands = brandsToAdd.Select(b => b.Name),
                customersNotOnList = notOnList.Select(x => new { name = x.Key, fields = PartNumbers.All.Where(d => d.Customer == x.Key).Select(d => d.Key), labels = x.Value.Fields.OrderBy(f => f), parts = x.Value.Parts.Count }),
                headers = firstHeaders, missing = firstMissing, unused = firstUnused, allTabs, tabs,
                newLines = linesToAdd.Select(l => l.Name), rows,
            });
        }).RequireAny(Permissions.PartsEdit).ImportsOn();

        g.MapGet("/parts/export", async (Guid lineId, string? format, TorqdDb db) =>
        {
            var line = await db.ProductLines.AsNoTracking().FirstOrDefaultAsync(l => l.Id == lineId);
            if (line is null) return Results.NotFound();
            var parts = await db.Parts.AsNoTracking().Where(p => p.ProductLineId == lineId).OrderBy(p => p.PartKey)
                .Select(p => new { p.Id, p.PartNumber, p.Description, p.DrawingNumber, p.Customer, p.Upc, p.Notes, p.Attributes }).ToListAsync();
            var linkedNumbers = (await (from k in db.PartDrawingLinks.AsNoTracking()
                                        join p in db.Parts.AsNoTracking() on k.PartId equals p.Id
                                        join d in db.Drawings.AsNoTracking() on k.DrawingId equals d.Id
                                        where p.ProductLineId == lineId
                                        orderby d.NumberKey
                                        select new { k.PartId, d.DrawingNumber }).ToListAsync())
                .GroupBy(x => x.PartId).ToDictionary(x => x.Key, x => string.Join("; ", x.Select(y => y.DrawingNumber)));
            // the part's other numbers (OR #, LINYI PN ...) get a column each when any part in the line has one
            var nums = parts.ToDictionary(r => r.Id, r => PartNumbers.Read(r.Attributes));
            var numCols = PartNumbers.All.Where(a => nums.Values.Any(v => v.ContainsKey(a.Key))).ToList();
            string[] head = ["Part number", "Description", "Drawing number", "Customer", "UPC", .. numCols.Select(a => a.Label), "Notes", "Linked drawing"];
            var data = parts.Select(r => (string[])[r.PartNumber, r.Description ?? "", r.DrawingNumber ?? "", r.Customer ?? "", r.Upc ?? "",
                .. numCols.Select(a => nums[r.Id].GetValueOrDefault(a.Key) ?? ""), r.Notes ?? "", linkedNumbers.GetValueOrDefault(r.Id) ?? ""]).ToList();
            // The download is named after the product line exactly as written; characters Windows can't store become a space.
            var baseName = new string(line.Name.Select(c => "\\/:*?\"<>|".Contains(c) ? ' ' : c).ToArray()).Trim();
            if (format == "xlsx")
            {
                using var wb = new XLWorkbook();
                var ws = wb.AddWorksheet("Parts");
                for (var c = 0; c < head.Length; c++) { ws.Cell(1, c + 1).Value = head[c]; ws.Cell(1, c + 1).Style.Font.Bold = true; }
                for (var r = 0; r < data.Count; r++) for (var c = 0; c < head.Length; c++) ws.Cell(r + 2, c + 1).SetValue(data[r][c]);
                ws.Columns().AdjustToContents();
                var ms = new MemoryStream(); wb.SaveAs(ms);
                return Results.File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{baseName}.xlsx");
            }
            var sb = new StringBuilder();
            static string Esc(string v) => v.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{v.Replace("\"", "\"\"")}\"" : v;
            sb.AppendLine(string.Join(",", head));
            foreach (var r in data) sb.AppendLine(string.Join(",", r.Select(Esc)));
            return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv", $"{baseName}.csv");
        }).RequireAny(Permissions.EngView);

        // ---------- Manual links ----------
        g.MapPut("/parts/{id:guid}/link", async (Guid id, LinkSet req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var p = await db.Parts.FirstOrDefaultAsync(x => x.Id == id);
            var d = await db.Drawings.AsNoTracking().FirstOrDefaultAsync(x => x.Id == req.DrawingId);
            if (p is null || d is null) return Results.NotFound();
            var existing = await db.PartDrawingLinks.Where(k => k.PartId == id).ToListAsync();
            if (req.Add)
            {
                if (existing.Any(k => k.DrawingId == d.Id)) return Results.Ok(new { id });
            }
            else
            {
                // Change link swaps a part's one drawing. A part with several has each one unlinked by itself, or another drawing is added.
                if (existing.Count > 1) return Validate.Problem($"{p.PartNumber} has {existing.Count} linked drawings. Unlink the one you want to replace, or add the drawing instead.", 409);
                db.PartDrawingLinks.RemoveRange(existing);
            }
            db.PartDrawingLinks.Add(new PartDrawingLink { PartId = id, DrawingId = d.Id, LinkedByName = (await current.GetAsync())?.DisplayName, Method = "manual" });
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "part", id.ToString(), $"Linked part {p.PartNumber} to drawing {d.DrawingNumber}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.PartsLink);

        // Unlinks one drawing (drawingId) or, without it, every drawing on the part.
        g.MapDelete("/parts/{id:guid}/link", async (Guid id, Guid? drawingId, TorqdDb db, AuditTrail audit) =>
        {
            var ks = await db.PartDrawingLinks.Where(x => x.PartId == id && (drawingId == null || x.DrawingId == drawingId)).ToListAsync();
            if (ks.Count == 0) return Results.NoContent();
            db.PartDrawingLinks.RemoveRange(ks);
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "part", id.ToString(), ks.Count == 1 ? "Unlinked a drawing from the part" : $"Unlinked {ks.Count} drawings from the part");
            return Results.NoContent();
        }).RequireAny(Permissions.PartsLink);

        // ---------- Link drawings / Link parts: runs only when pressed, preview first ----------
        g.MapPost("/links/preview", async (LinkScope req, TorqdDb db) => Results.Ok(await PreviewAsync(req, db))).RequireAny(Permissions.PartsLink);

        g.MapPost("/links/apply", async (LinkApply req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var me = (await current.GetAsync())?.DisplayName;
            var partIds = req.Pairs.Select(x => x.PartId).Distinct().ToList();
            var drawingIds = req.Pairs.Select(x => x.DrawingId).Distinct().ToList();
            var parts = await db.Parts.Where(p => partIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
            var drawings = await db.Drawings.AsNoTracking().Where(d => drawingIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id);
            var assemblies = await db.PartAssemblies.AsNoTracking().Where(a => partIds.Contains(a.PartId)).ToDictionaryAsync(a => a.PartId);
            var have = (await db.PartDrawingLinks.Where(k => partIds.Contains(k.PartId)).Select(k => new { k.PartId, k.DrawingId }).ToListAsync())
                .Select(k => (k.PartId, k.DrawingId)).ToHashSet();
            var paths = await Torqd.Api.Work.WorkOrderEndpoints.DrawingFolderPathsAsync(db);
            var done = 0;
            var skipped = new List<object>();
            foreach (var pair in req.Pairs.DistinctBy(x => (x.PartId, x.DrawingId)))
            {
                // Each pair is checked again. A link that is already there is left as it is. Nothing already linked is removed.
                if (!parts.TryGetValue(pair.PartId, out var p) || !drawings.TryGetValue(pair.DrawingId, out var d)) { skipped.Add(new { pair.PartId, reason = "Part or drawing no longer exists." }); continue; }
                if (have.Contains((p.Id, d.Id))) continue;
                var folderPath = d.FolderId is { } fid && paths.TryGetValue(fid, out var path) ? path : null;
                if (DrawingMatch.IsOld(d.DrawingNumber, d.Title, folderPath)) { skipped.Add(new { pair.PartId, reason = $"{d.DrawingNumber} is an OLD drawing, so it was skipped." }); continue; }
                assemblies.TryGetValue(p.Id, out var asm);
                var method = LinkMethod(p, asm, d);
                if (method is null) { skipped.Add(new { pair.PartId, reason = $"{p.PartNumber}'s Drawing number no longer matches {d.DrawingNumber}." }); continue; }
                db.PartDrawingLinks.Add(new PartDrawingLink { PartId = p.Id, DrawingId = d.Id, LinkedByName = me, Method = method });
                have.Add((p.Id, d.Id));
                done++;
            }
            await db.SaveChangesAsync();
            if (done > 0) await audit.RecordAsync("edit", "part", "many", $"Linked {done} parts to drawings by Drawing number");
            return Results.Ok(new { linked = done, skipped });
        }).RequireAny(Permissions.PartsLink);
    }

    /// <summary>drawing-number, sensen or jinbo when the drawing still matches the part. Null when it does not, so the link is not saved.</summary>
    static string? LinkMethod(Part part, PartAssembly? asm, Drawing drawing)
    {
        if (drawing.NumberKey.Length == 0) return null;
        if (DrawingKeys.Key(part.DrawingNumber) == drawing.NumberKey) return "drawing-number";
        if (asm is not null && DrawingKeys.Key(asm.SensenNumber) == drawing.NumberKey) return "sensen";
        if (asm is not null && DrawingMatch.Tokens(asm.JinboPn).Any(t => DrawingMatch.JinboMatches(t, drawing.DrawingNumber))) return "jinbo";
        return null;
    }

    public static async Task<object> PreviewAsync(LinkScope req, TorqdDb db)
    {
        var parts = db.Parts.AsNoTracking().AsQueryable();
        if (req.ProductLineId is { } l) parts = parts.Where(p => p.ProductLineId == l);
        var list = await parts.Select(p => new { p.Id, p.PartNumber, p.DrawingNumber, p.ProductLineId }).ToListAsync();
        var lines = await db.ProductLines.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name);
        var drawingsQ = db.Drawings.AsNoTracking().AsQueryable();
        if (req.DrawingId is { } did) drawingsQ = drawingsQ.Where(d => d.Id == did);
        var drawings = await drawingsQ.Select(d => new
        {
            d.Id, d.DrawingNumber, d.NumberKey, d.Title, d.FolderId, d.Vendor,
            revision = db.DrawingRevisions.Where(r => r.DrawingId == d.Id).OrderByDescending(r => r.Seq).Select(r => r.Revision).FirstOrDefault(),
        }).ToListAsync();
        var paths = await Torqd.Api.Work.WorkOrderEndpoints.DrawingFolderPathsAsync(db);
        string? PathOf(Guid? folderId) => folderId is { } fid && paths.TryGetValue(fid, out var p) ? p : null;
        bool Old(Guid? folderId, string number, string? title) => DrawingMatch.IsOld(number, title, PathOf(folderId));
        // A number that is on 2+ drawings (same file name in different folders) is ambiguous: it is not matched automatically.
        // OLD drawings are not candidates.
        var byKey = drawings.Where(d => d.NumberKey.Length > 0 && !Old(d.FolderId, d.DrawingNumber, d.Title))
            .GroupBy(d => d.NumberKey).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First());
        var allDrawings = await db.Drawings.AsNoTracking().Select(d => new { d.Id, d.DrawingNumber }).ToDictionaryAsync(d => d.Id, d => d.DrawingNumber);
        var ids = list.Select(p => p.Id).ToList();
        var assemblies = await db.PartAssemblies.AsNoTracking().Where(a => ids.Contains(a.PartId))
            .Select(a => new { a.PartId, a.SensenNumber, a.JinboPn }).ToDictionaryAsync(a => a.PartId);
        var links = (await db.PartDrawingLinks.AsNoTracking().Select(k => new { k.PartId, k.DrawingId }).ToListAsync())
            .GroupBy(k => k.PartId).ToDictionary(x => x.Key, x => x.Select(k => k.DrawingId).ToHashSet());

        var matches = new List<object>(); var unmatched = new List<object>(); var already = new List<object>();
        var noNumber = 0;
        foreach (var p in list.OrderBy(p => p.PartNumber, StringComparer.OrdinalIgnoreCase))
        {
            var key = DrawingKeys.Key(p.DrawingNumber);
            var line = lines.GetValueOrDefault(p.ProductLineId);
            assemblies.TryGetValue(p.Id, out var asm);
            var linkedSet = links.GetValueOrDefault(p.Id) ?? [];
            var senKey = DrawingKeys.Key(asm?.SensenNumber);
            var tokens = DrawingMatch.Tokens(asm?.JinboPn).ToList();
            if (linkedSet.Count > 0)
            {
                var linkedNames = linkedSet.Select(id => allDrawings.GetValueOrDefault(id)).Where(n => n is not null).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
                var linkedDrawing = linkedNames.Count == 0 ? null : string.Join(", ", linkedNames);
                var same = linkedNames.Count == 1 && DrawingKeys.Key(linkedNames[0]) == key;
                if (req.DrawingId is null || byKey.ContainsKey(key) || linkedSet.Contains(req.DrawingId.Value))
                    already.Add(new { partId = p.Id, p.PartNumber, line, p.DrawingNumber, linkedDrawing, same });
            }
            var proposed = new List<(Guid Id, string Number, string? Revision, string? Source, string Via)>();
            void Add(Guid id, string number, string? revision, Guid? folderId, string? title, string? vendor, string via)
            {
                if (proposed.Any(x => x.Id == id) || linkedSet.Contains(id)) return;
                proposed.Add((id, number, revision, DrawingMatch.Label(vendor, PathOf(folderId), title), via));
            }
            // A part that already has a drawing keeps it. Its Drawing number is not used to add another one.
            // Sensen # and Jinbo part # still add any drawing that is not linked yet.
            if (linkedSet.Count == 0 && key.Length > 0 && byKey.TryGetValue(key, out var byNumber))
                Add(byNumber.Id, byNumber.DrawingNumber, byNumber.revision, byNumber.FolderId, byNumber.Title, byNumber.Vendor, "Drawing number");
            if (senKey.Length > 0 && byKey.TryGetValue(senKey, out var bySensen))
                Add(bySensen.Id, bySensen.DrawingNumber, bySensen.revision, bySensen.FolderId, bySensen.Title, bySensen.Vendor, "Sensen #");
            if (tokens.Count > 0)
            {
                foreach (var d in drawings)
                {
                    if (Old(d.FolderId, d.DrawingNumber, d.Title)) continue;
                    if (tokens.Any(t => DrawingMatch.JinboMatches(t, d.DrawingNumber)))
                        Add(d.Id, d.DrawingNumber, d.revision, d.FolderId, d.Title, d.Vendor, "Jinbo part #");
                }
            }
            foreach (var m in proposed)
                matches.Add(new { partId = p.Id, p.PartNumber, line, p.DrawingNumber, drawingId = m.Id, drawing = m.Number, revision = m.Revision, source = m.Source, via = m.Via });
            if (proposed.Count > 0 || linkedSet.Count > 0) continue;
            var tried = p.DrawingNumber ?? asm?.SensenNumber ?? (tokens.Count > 0 ? string.Join(", ", tokens) : null);
            if (string.IsNullOrWhiteSpace(tried)) { if (req.DrawingId is null) noNumber++; }
            else if (req.DrawingId is null)
                unmatched.Add(new { partId = p.Id, p.PartNumber, line, drawingNumber = tried });
        }
        return new { matches, unmatched, alreadyLinked = already, noDrawingNumber = noNumber };
    }

    static async Task<IResult?> CheckPart(PartSave req, Guid? id, TorqdDb db)
    {
        if (Validate.Required(req.PartNumber, "Part number", 100) is { } e1) return Validate.Problem(e1);
        if ((req.Description?.Length ?? 0) > 500 || (req.DrawingNumber?.Length ?? 0) > 100 || (req.Customer?.Length ?? 0) > 200 || (req.Notes?.Length ?? 0) > 2000 || (req.Upc?.Trim().Length ?? 0) > 14)
            return Validate.Problem("A value is too long.");
        if (req.Numbers is { } nums && PartNumbers.Clean(nums).Error is { } nerr) return Validate.Problem(nerr);
        if (!await db.ProductLines.AnyAsync(l => l.Id == req.ProductLineId)) return Validate.Problem("Pick a product line.");
        if (req.CustomerIds is { Count: > 0 } ids && await db.Customers.CountAsync(c => ids.Distinct().Contains(c.Id)) != ids.Distinct().Count())
            return Validate.Problem("A customer picked is no longer on the customer list. Pick again.");
        if (req.BrandIds is { Count: > 0 } bids && await db.Brands.CountAsync(b => bids.Distinct().Contains(b.Id)) != bids.Distinct().Count())
            return Validate.Problem("A brand picked is no longer on the brand list. Pick again.");
        var key = req.PartNumber.Trim().ToLowerInvariant();
        if (await db.Parts.AnyAsync(p => p.PartKey == key && p.Id != id)) return Validate.Problem("That part number is already in the Part Master.", 409);
        return null;
    }

    /// <summary>
    /// A save that types the customer (the quick row in the Part Master) instead of picking: a name on the customer list is that customer;
    /// any other text is kept as typed, except on a part that already has customers picked, whose customers then stay as they are.
    /// </summary>
    static async Task<PartSave> TypedCustomerAsync(TorqdDb db, PartSave req, Guid? id)
    {
        if (req.CustomerIds is not null) return req;
        var key = req.Customer?.Trim().ToLowerInvariant() ?? "";
        var match = key.Length == 0 ? null : await db.Customers.Where(c => c.NameKey == key).Select(c => (Guid?)c.Id).FirstOrDefaultAsync();
        if (match is { } m) return req with { CustomerIds = [m] };
        if (id is { } pid && await db.PartCustomers.AnyAsync(k => k.PartId == pid))
            return req with { CustomerIds = await db.PartCustomers.Where(k => k.PartId == pid).Select(k => k.CustomerId).ToListAsync() };
        return req;
    }

    /// <summary>Sets the part's customers to those picked (null: unchanged). Returns the audit wording for the change, or "".</summary>
    static async Task<string> SetCustomersAsync(TorqdDb db, Part p, List<Guid>? ids, string? by)
    {
        if (ids is null) return "";
        var want = ids.Distinct().ToHashSet();
        var have = await db.PartCustomers.Where(k => k.PartId == p.Id).ToListAsync();
        var gone = have.Where(k => !want.Contains(k.CustomerId)).ToList();
        var added = want.Where(c => have.All(k => k.CustomerId != c)).ToList();
        db.PartCustomers.RemoveRange(gone);
        db.PartCustomers.AddRange(added.Select(c => new PartCustomer { PartId = p.Id, CustomerId = c, AddedByName = by }));
        await db.SaveChangesAsync();
        await PartCustomerNames.RefreshAsync(db, [p.Id]);
        if (gone.Count == 0 && added.Count == 0) return "";
        var names = await db.Customers.Where(c => added.Contains(c.Id) || gone.Select(g => g.CustomerId).Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name);
        var parts = new List<string>();
        if (added.Count > 0) parts.Add("added customer " + string.Join(", ", added.Select(c => names.GetValueOrDefault(c) ?? "?")));
        if (gone.Count > 0) parts.Add("removed customer " + string.Join(", ", gone.Select(g => names.GetValueOrDefault(g.CustomerId) ?? "?")));
        return " (" + string.Join("; ", parts) + ")";
    }

    /// <summary>Sets the part's brands to those picked (null: unchanged). Returns the audit wording for the change, or "".</summary>
    static async Task<string> SetBrandsAsync(TorqdDb db, Part p, List<Guid>? ids, string? by)
    {
        if (ids is null) return "";
        var want = ids.Distinct().ToHashSet();
        var have = await db.PartBrands.Where(k => k.PartId == p.Id).ToListAsync();
        var gone = have.Where(k => !want.Contains(k.BrandId)).ToList();
        var added = want.Where(b => have.All(k => k.BrandId != b)).ToList();
        if (gone.Count == 0 && added.Count == 0) return "";
        db.PartBrands.RemoveRange(gone);
        db.PartBrands.AddRange(added.Select(b => new PartBrand { PartId = p.Id, BrandId = b, AddedByName = by }));
        await db.SaveChangesAsync();
        var names = await db.Brands.Where(b => added.Contains(b.Id) || gone.Select(g => g.BrandId).Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Name);
        var parts = new List<string>();
        if (added.Count > 0) parts.Add("added brand " + string.Join(", ", added.Select(b => names.GetValueOrDefault(b) ?? "?")));
        if (gone.Count > 0) parts.Add("removed brand " + string.Join(", ", gone.Select(g => names.GetValueOrDefault(g.BrandId) ?? "?")));
        return " (" + string.Join("; ", parts) + ")";
    }

    static void Apply(Part p, PartSave req, string? by)
    {
        p.ProductLineId = req.ProductLineId;
        p.PartNumber = req.PartNumber.Trim();
        p.PartKey = p.PartNumber.ToLowerInvariant();
        p.Description = Clean(req.Description);
        p.DrawingNumber = Clean(req.DrawingNumber);
        if (req.CustomerIds is null) p.Customer = Clean(req.Customer); // with customers picked, the text follows them (see SetCustomersAsync)
        p.Notes = Clean(req.Notes);
        if (req.Upc is not null) p.Upc = Clean(req.Upc);
        if (req.Numbers is { } nums)
        {
            // only the fields sent change; a field sent blank is cleared, any other number the part has stays as it is
            var cur = PartNumbers.Read(p.Attributes); var kept = PartNumbers.Clean(nums).Values;
            foreach (var k in nums.Keys) { cur.Remove(k); if (kept.TryGetValue(k, out var v)) cur[k] = v; }
            p.Attributes = PartNumbers.Write(cur);
        }
        p.UpdatedAt = DateTime.UtcNow;
        p.UpdatedByName = by;
    }
}
