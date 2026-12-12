using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;
using Torqd.Api.Work;
using static Torqd.Api.Quality.QmsRules;

namespace Torqd.Api.Quality;

public record SupplierSave(string? Code, string? Name, string? Commodity, string? SupplierType, string? Certification, DateOnly? CertificateExpires,
    string? Risk, string? ContactName, string? ContactEmail, string? Phone, string? Country, string? QualityRequirements, string? Notes);
public record ScorecardSave(string Period, decimal QualityPpm, decimal OnTimePercent, int Responsiveness, string? Comments);
public record ScarSave(Guid? SupplierId, string? Number, string? Title, string? Problem, Guid? NcrId, Guid? PartId, string? PartNumber,
    int? QuantityAffected, DateOnly? IssuedOn, DateOnly? ResponseDue, string? Containment, string? RootCause, string? CorrectiveAction, string? Verification);

/// <summary>Approved supplier list, scorecards and SCARs.</summary>
public static class SupplierEndpoints
{
    public static void MapSuppliers(this WebApplication app)
    {
        var g = app.MapGroup("/api/suppliers");

        g.MapGet("", async (string? status, string? q, TorqdDb db) =>
        {
            var rows = db.Suppliers.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(status)) rows = rows.Where(x => x.Status == status);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{SystemEndpoints.EscapeLike(q.Trim())}%";
                rows = rows.Where(x => EF.Functions.ILike(x.Code, like, "\\") || EF.Functions.ILike(x.Name, like, "\\") || EF.Functions.ILike(x.Commodity ?? "", like, "\\"));
            }
            var list = await rows.OrderBy(x => x.Name).Take(2000).ToListAsync();
            var ids = list.Select(x => x.Id).ToList();
            var latest = await db.SupplierScorecards.AsNoTracking().Where(s => ids.Contains(s.SupplierId))
                .GroupBy(s => s.SupplierId).Select(g => g.OrderByDescending(s => s.CreatedAt).First()).ToListAsync();
            var open = await db.Scars.AsNoTracking().Where(s => ids.Contains(s.SupplierId) && s.Status != "Closed").GroupBy(s => s.SupplierId)
                .Select(g => new { g.Key, n = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.n);
            return Results.Ok(list.Select(s => new
            {
                s.Id, s.Code, s.Name, s.Commodity, s.SupplierType, s.Certification, s.CertificateExpires, s.Risk, s.Status, s.ErpId,
                rating = latest.FirstOrDefault(l => l.SupplierId == s.Id)?.Rating, score = latest.FirstOrDefault(l => l.SupplierId == s.Id)?.Score,
                openScars = open.GetValueOrDefault(s.Id),
            }));
        }).RequireAny(Permissions.SuppliersView);

        g.MapGet("/options", () => Results.Ok(new { types = SupplierTypes, certifications = Certifications, risks = Risks, moves = SupplierMoves, scarStages = ScarStages }))
            .RequireAny(Permissions.SuppliersView);

        g.MapGet("/{id:guid}", async (Guid id, TorqdDb db) =>
        {
            var s = await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (s is null) return Results.NotFound();
            var cards = await db.SupplierScorecards.AsNoTracking().Where(x => x.SupplierId == id).OrderByDescending(x => x.CreatedAt).ToListAsync();
            var scars = await db.Scars.AsNoTracking().Where(x => x.SupplierId == id).OrderByDescending(x => x.CreatedAt)
                .Select(x => new { x.Id, x.Number, x.Title, x.Status, x.IssuedOn, x.ResponseDue }).ToListAsync();
            var ncrs = await db.NcrRecords.AsNoTracking().Where(n => n.SourceType == NcrRaise.Supplier && n.SourceId == id)
                .OrderByDescending(n => n.CreatedAt).Select(n => new { n.Id, n.Number, n.Status }).ToListAsync();
            return Results.Ok(new { supplier = s, scorecards = cards, scars, ncrs, next = SupplierMoves.GetValueOrDefault(s.Status) ?? [] });
        }).RequireAny(Permissions.SuppliersView);

        g.MapPost("/{id:guid}/ncr", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            if (!await db.Suppliers.AnyAsync(x => x.Id == id)) return Results.NotFound();
            var me = (await current.GetAsync())!;
            var draft = new NcrRaise.Draft(null, null, null, null, null, null, NcrRaise.Who(null, me.DisplayName), NcrRaise.Today(), null, null);
            return await NcrRaise.Open(db, current, audit, NcrRaise.Supplier, id, draft, "An NCR is already open for this supplier.", once: false);
        }).RequireAny(Permissions.NcrCreate);

        g.MapPost("", async (SupplierSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var me = (await current.GetAsync())!;
            var s = new Supplier { CreatedByName = me.DisplayName, UpdatedByName = me.DisplayName };
            if (Apply(s, req) is { } err) return Validate.Problem(err);
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync("LOCK TABLE suppliers IN SHARE ROW EXCLUSIVE MODE");
            if (string.IsNullOrWhiteSpace(req.Code)) s.Code = await NextCodeAsync(db);
            s.CodeKey = s.Code.ToUpperInvariant();
            if (await db.Suppliers.AnyAsync(x => x.CodeKey == s.CodeKey)) return Validate.Problem("That supplier code is already used.", 409);
            db.Suppliers.Add(s);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await audit.RecordAsync("create", "supplier", s.Id.ToString(), $"Added supplier {s.Code} {s.Name}");
            return Results.Created($"/api/suppliers/{s.Id}", new { id = s.Id, code = s.Code });
        }).RequireAny(Permissions.SuppliersEdit);

        g.MapPut("/{id:guid}", async (Guid id, SupplierSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var s = await db.Suppliers.FirstOrDefaultAsync(x => x.Id == id);
            if (s is null) return Results.NotFound();
            if (Apply(s, req) is { } err) return Validate.Problem(err);
            var key = s.Code.ToUpperInvariant();
            if (key != s.CodeKey && await db.Suppliers.AnyAsync(x => x.CodeKey == key && x.Id != id)) return Validate.Problem("That supplier code is already used.", 409);
            s.CodeKey = key;
            s.UpdatedAt = DateTime.UtcNow; s.UpdatedByName = (await current.GetAsync())!.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "supplier", s.Id.ToString(), $"Edited supplier {s.Code}");
            return Results.Ok(new { id = s.Id });
        }).RequireAny(Permissions.SuppliersEdit);

        g.MapPost("/{id:guid}/status", async (Guid id, StatusMove req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var s = await db.Suppliers.FirstOrDefaultAsync(x => x.Id == id);
            if (s is null) return Results.NotFound();
            if (SupplierBlock(s, req.Status, req.Reason) is { } why) return Validate.Problem(why, 409);
            var from = s.Status;
            s.Status = req.Status; s.StatusReason = Clean(req.Reason);
            s.UpdatedAt = DateTime.UtcNow; s.UpdatedByName = (await current.GetAsync())!.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("status", "supplier", s.Id.ToString(), $"{s.Code}: {from} → {s.Status}{(s.StatusReason is null ? "" : $" ({s.StatusReason})")}");
            return Results.Ok(new { status = s.Status });
        }).RequireAny(Permissions.SuppliersApprove);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var s = await db.Suppliers.FirstOrDefaultAsync(x => x.Id == id);
            if (s is null) return Results.NotFound();
            if (await db.Scars.AnyAsync(x => x.SupplierId == id)) return Validate.Problem("This supplier has SCARs. Disqualify it instead.", 409);
            await db.CapaRecords.Where(x => x.SupplierId == id).ExecuteUpdateAsync(u => u.SetProperty(x => x.SupplierId, (Guid?)null));
            db.Suppliers.Remove(s);
            await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "supplier", id.ToString(), $"Deleted supplier {s.Code}");
            return Results.NoContent();
        }).RequireAny(Permissions.SuppliersDelete);

        // ---- scorecards ---------------------------------------------------
        g.MapPost("/{id:guid}/scorecards", async (Guid id, ScorecardSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var s = await db.Suppliers.FirstOrDefaultAsync(x => x.Id == id);
            if (s is null) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(req.Period) || req.Period.Trim().Length > 40) return Validate.Problem("Type the period, for example 2026-Q4.");
            if (req.QualityPpm < 0) return Validate.Problem("PPM can't be negative.");
            if (req.OnTimePercent is < 0 or > 100) return Validate.Problem("On-time delivery is 0 to 100%.");
            if (req.Responsiveness is < 1 or > 10) return Validate.Problem("Responsiveness is 1 to 10.");
            var period = req.Period.Trim();
            if (await db.SupplierScorecards.AnyAsync(x => x.SupplierId == id && x.Period == period)) return Validate.Problem("There's already a scorecard for that period.", 409);
            var scars = await db.Scars.CountAsync(x => x.SupplierId == id && x.Status != "Closed");
            var (score, rating) = Score(req.QualityPpm, req.OnTimePercent, req.Responsiveness, scars);
            var me = (await current.GetAsync())!;
            var card = new SupplierScorecard { SupplierId = id, Period = period, QualityPpm = req.QualityPpm, OnTimePercent = req.OnTimePercent, Responsiveness = req.Responsiveness, ScarCount = scars, Score = score, Rating = rating, Comments = Clean(req.Comments), CreatedByName = me.DisplayName };
            db.SupplierScorecards.Add(card);
            var downgraded = false;
            if (rating == "D" && s.Status == "Approved") { s.Status = "Conditional"; s.StatusReason = $"Scorecard {period} rated D"; downgraded = true; }
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "supplier", id.ToString(), $"{s.Code}: scorecard {period} {score} ({rating}){(downgraded ? ", moved to Conditional" : "")}");
            return Results.Ok(new { id = card.Id, score, rating, supplierStatus = s.Status });
        }).RequireAny(Permissions.SuppliersEdit);

        // ---- SCARs --------------------------------------------------------
        var scar = app.MapGroup("/api/scars");
        scar.MapGet("", async (string? status, TorqdDb db) =>
        {
            var rows = db.Scars.AsNoTracking().AsQueryable();
            if (status == "open") rows = rows.Where(x => x.Status != "Closed");
            else if (!string.IsNullOrWhiteSpace(status)) rows = rows.Where(x => x.Status == status);
            var list = await rows.OrderByDescending(x => x.CreatedAt).Take(1000).ToListAsync();
            var names = await db.Suppliers.AsNoTracking().Where(s => list.Select(l => l.SupplierId).Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name);
            return Results.Ok(list.Select(x => new { x.Id, x.Number, x.Title, x.Status, x.IssuedOn, x.ResponseDue, x.PartNumber, x.SupplierId, supplierName = names.GetValueOrDefault(x.SupplierId) }));
        }).RequireAny(Permissions.SuppliersView);

        scar.MapGet("/{id:guid}", async (Guid id, TorqdDb db) =>
        {
            var x = await db.Scars.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
            if (x is null) return Results.NotFound();
            var supplier = await db.Suppliers.AsNoTracking().Where(s => s.Id == x.SupplierId).Select(s => new { s.Id, s.Code, s.Name }).FirstAsync();
            var ncr = x.NcrId is { } n ? await db.NcrRecords.AsNoTracking().Where(r => r.Id == n).Select(r => new { r.Id, r.Number }).FirstOrDefaultAsync() : null;
            var at = Array.IndexOf(ScarStages, x.Status);
            var next = x.Status == "Escalated" ? new[] { "Containment" } : at >= 0 && at + 1 < ScarStages.Length ? new[] { ScarStages[at + 1], "Escalated" } : Array.Empty<string>();
            return Results.Ok(new { scar = x, supplier, ncr, next });
        }).RequireAny(Permissions.SuppliersView);

        scar.MapPost("/{id:guid}/ncr", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var x = await db.Scars.FirstOrDefaultAsync(s => s.Id == id);
            if (x is null) return Results.NotFound();
            if (x.NcrId is not null) return Validate.Problem("An NCR is already open for this SCAR.", 409);
            var me = (await current.GetAsync())!;
            var (partId, number, description) = await NcrRaise.PartAsync(db, x.PartId, x.PartNumber, null);
            var draft = new NcrRaise.Draft(
                partId, number, description, await NcrRaise.DrawingAsync(db, null, partId),
                x.QuantityAffected, NcrRaise.JoinFound([x.Problem]), NcrRaise.Who(null, me.DisplayName),
                NcrRaise.Today(), null, null);
            return await NcrRaise.Open(db, current, audit, NcrRaise.Scar, x.Id, draft, "An NCR is already open for this SCAR.",
                async ncr => { x.NcrId = ncr.Id; await Task.CompletedTask; });
        }).RequireAny(Permissions.NcrCreate);

        scar.MapPost("", async (ScarSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var me = (await current.GetAsync())!;
            var x = new ScarRecord { CreatedByName = me.DisplayName, UpdatedByName = me.DisplayName, IssuedOn = DateOnly.FromDateTime(DateTime.UtcNow) };
            if (await ApplyScarAsync(db, x, req) is { } err) return Validate.Problem(err);
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync("LOCK TABLE scar_records IN SHARE ROW EXCLUSIVE MODE");
            if (string.IsNullOrWhiteSpace(req.Number)) x.Number = NextNumber("SCAR", LocalYear(), await db.Scars.Select(s => s.NumberKey).ToListAsync());
            x.NumberKey = x.Number.ToUpperInvariant();
            if (await db.Scars.AnyAsync(s => s.NumberKey == x.NumberKey)) return Validate.Problem("That SCAR number is already used.", 409);
            db.Scars.Add(x);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await audit.RecordAsync("create", "scar", x.Id.ToString(), $"Issued {x.Number}");
            return Results.Created($"/api/scars/{x.Id}", new { id = x.Id, number = x.Number });
        }).RequireAny(Permissions.ScarEdit);

        scar.MapPut("/{id:guid}", async (Guid id, ScarSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var x = await db.Scars.FirstOrDefaultAsync(s => s.Id == id);
            if (x is null) return Results.NotFound();
            if (x.Status == "Closed") return Validate.Problem("A closed SCAR can't be edited.", 409);
            if (await ApplyScarAsync(db, x, req with { SupplierId = req.SupplierId ?? x.SupplierId }) is { } err) return Validate.Problem(err);
            var key = x.Number.ToUpperInvariant();
            if (key != x.NumberKey && await db.Scars.AnyAsync(s => s.NumberKey == key && s.Id != id)) return Validate.Problem("That SCAR number is already used.", 409);
            x.NumberKey = key;
            x.UpdatedAt = DateTime.UtcNow; x.UpdatedByName = (await current.GetAsync())!.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "scar", x.Id.ToString(), $"Edited {x.Number}");
            return Results.Ok(new { id = x.Id });
        }).RequireAny(Permissions.ScarEdit);

        scar.MapPost("/{id:guid}/status", async (Guid id, StatusMove req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var x = await db.Scars.FirstOrDefaultAsync(s => s.Id == id);
            if (x is null) return Results.NotFound();
            if (req.Status == "Closed" && !(await current.PermissionsAsync()).Contains(Permissions.ScarClose)) return Validate.Problem("Closing a SCAR needs the Close SCARs permission.", 403);
            if (req.Status == "Escalated" && string.IsNullOrWhiteSpace(req.Reason)) return Validate.Problem("Type why the SCAR is escalated.");
            if (ScarBlock(x, req.Status) is { } why) return Validate.Problem(why, 409);
            var from = x.Status;
            x.Status = req.Status;
            x.ClosedAt = req.Status == "Closed" ? DateTime.UtcNow : null;
            x.UpdatedAt = DateTime.UtcNow; x.UpdatedByName = (await current.GetAsync())!.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("status", "scar", x.Id.ToString(), $"{x.Number}: {from} → {x.Status}{(string.IsNullOrWhiteSpace(req.Reason) ? "" : $" ({req.Reason.Trim()})")}");
            return Results.Ok(new { status = x.Status });
        }).RequireAny(Permissions.ScarEdit, Permissions.ScarClose);

        scar.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var x = await db.Scars.FirstOrDefaultAsync(s => s.Id == id);
            if (x is null) return Results.NotFound();
            if (x.Status == "Closed") return Validate.Problem("A closed SCAR is a quality record and can't be deleted.", 409);
            db.Scars.Remove(x);
            await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "scar", id.ToString(), $"Deleted {x.Number}");
            return Results.NoContent();
        }).RequireAny(Permissions.SuppliersDelete, Permissions.ScarClose);
    }

    static async Task<string> NextCodeAsync(TorqdDb db)
    {
        var taken = await db.Suppliers.Where(x => x.CodeKey.StartsWith("SUP-")).Select(x => x.CodeKey).ToListAsync();
        var max = 0;
        foreach (var k in taken) if (int.TryParse(k[4..], out var n) && n > max) max = n;
        return $"SUP-{max + 1:0000}";
    }

    static string? Apply(Supplier s, SupplierSave r)
    {
        if ((Pick(r.SupplierType, SupplierTypes, "Type") ?? Pick(r.Certification, Certifications, "Certification") ?? Pick(r.Risk, Risks, "Risk")) is { } bad) return bad;
        if (!string.IsNullOrWhiteSpace(r.Code)) s.Code = r.Code.Trim();
        if (s.Code.Length > 40) return "The code can be up to 40 characters.";
        if (r.Name is not null) s.Name = r.Name.Trim();
        if (string.IsNullOrWhiteSpace(s.Name)) return "Type the supplier's name.";
        if (s.Name.Length > 300) return "The name can be up to 300 characters.";
        if (r.ContactEmail is { Length: > 0 } em && Validate.Email(em) is { } emErr) return emErr;
        s.Commodity = Clean(r.Commodity);
        if (r.SupplierType is not null) s.SupplierType = r.SupplierType;
        if (r.Certification is not null) s.Certification = r.Certification;
        if (r.Risk is not null) s.Risk = r.Risk;
        s.CertificateExpires = r.CertificateExpires; s.ContactName = Clean(r.ContactName); s.ContactEmail = Clean(r.ContactEmail);
        s.Phone = Clean(r.Phone); s.Country = Clean(r.Country); s.QualityRequirements = Clean(r.QualityRequirements); s.Notes = Clean(r.Notes);
        return null;
    }

    static async Task<string?> ApplyScarAsync(TorqdDb db, ScarRecord x, ScarSave r)
    {
        if (r.SupplierId is not { } sid || !await db.Suppliers.AnyAsync(s => s.Id == sid)) return "Pick the supplier.";
        x.SupplierId = sid;
        if (!string.IsNullOrWhiteSpace(r.Number)) x.Number = r.Number.Trim();
        if (x.Number.Length > 20) return "The number can be up to 20 characters.";
        if (r.Title is not null) x.Title = r.Title.Trim();
        if (string.IsNullOrWhiteSpace(x.Title)) return "Type a title.";
        if (r.Problem is not null) x.Problem = r.Problem.Trim();
        if (string.IsNullOrWhiteSpace(x.Problem)) return "Describe the problem.";
        if (r.NcrId is { } nid && !await db.NcrRecords.AnyAsync(n => n.Id == nid)) return "That NCR doesn't exist.";
        x.NcrId = r.NcrId;
        if (r.PartId is { } pid)
        {
            var p = await db.Parts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pid);
            if (p is null) return "That part isn't in the Part Master.";
            x.PartId = pid; x.PartNumber = Clean(r.PartNumber) ?? p.PartNumber;
        }
        else { x.PartId = null; x.PartNumber = Clean(r.PartNumber); }
        if (r.QuantityAffected is < 0) return "Quantity can't be negative.";
        x.QuantityAffected = r.QuantityAffected;
        if (r.IssuedOn is { } io) x.IssuedOn = io;
        x.ResponseDue = r.ResponseDue ?? x.ResponseDue ?? x.IssuedOn.AddDays(30);
        x.Containment = Clean(r.Containment); x.RootCause = Clean(r.RootCause); x.CorrectiveAction = Clean(r.CorrectiveAction); x.Verification = Clean(r.Verification);
        return null;
    }
}
