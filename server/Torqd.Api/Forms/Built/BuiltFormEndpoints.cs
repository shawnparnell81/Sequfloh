using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;

namespace Torqd.Api.Forms.Built;

public record DesignSave(string Title, string? DocumentId, string? Category, string? Description, string? RecordPrefix, string? LibraryKey);
public record DefinitionSave(JsonElement Definition);
public record ReleaseRequest(string? Rev, string? ChangeDescription, string? Password);
public record EntryStart(Guid? WorkOrderId, Guid? PartId, Guid? DrawingId, string? Reference);
public record EntrySave(Dictionary<string, string?> Values, string? Reference, DateTime? UpdatedAt);
public record SignRequest(string BlockKey, string? Password, string? Signature);

/// <summary>Forms built in TORQ'D: the designer's working definition, released versions, and records filled from them.</summary>
public static class BuiltFormEndpoints
{
    public static void MapBuiltForms(this WebApplication app)
    {
        var g = app.MapGroup("/api/forms/built");
        g.MapBuiltFormExport();
        g.MapBuiltFormLibrary();

        // ---------- Designs ----------
        g.MapGet("", async (string? q, bool? retired, TorqdDb db) =>
        {
            var d = db.FormDesigns.AsNoTracking().AsQueryable();
            if (retired != true) d = d.Where(x => x.Status != DesignStatus.Retired);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{SystemEndpoints.EscapeLike(q.Trim())}%";
                d = d.Where(x => EF.Functions.ILike(x.Title, like, "\\") || EF.Functions.ILike(x.DocumentId ?? "", like, "\\") || EF.Functions.ILike(x.Category ?? "", like, "\\"));
            }
            var rows = await d.OrderBy(x => x.SortOrder).ThenBy(x => x.TitleKey).Take(3000)
                .Select(x => new
                {
                    x.Id, x.DocumentId, x.Title, x.Category, x.Status, x.Rev, x.CurrentVersion, x.ReleasedAt, x.ApprovedByName, x.LibraryKey, x.UpdatedAt,
                    entries = db.FormEntries.Count(e => e.DesignId == x.Id),
                }).ToListAsync();
            return Results.Ok(rows);
        }).RequireAny(Permissions.FormsView);

        g.MapGet("/{id:guid}", async (Guid id, TorqdDb db) =>
        {
            var d = await db.FormDesigns.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            var versions = await db.FormDesignVersions.AsNoTracking().Where(v => v.DesignId == id).OrderByDescending(v => v.Number)
                .Select(v => new { v.Number, v.DocumentId, v.Rev, v.Title, v.ChangeDescription, v.ReleasedAt, v.ApprovedByName }).ToListAsync();
            var entries = await EntryRows(db, db.FormEntries.AsNoTracking().Where(e => e.DesignId == id)).Take(300).ToListAsync();
            var released = await db.FormDesignVersions.AsNoTracking().Where(v => v.DesignId == id && v.Number == d.CurrentVersion).Select(v => v.DefinitionJson).FirstOrDefaultAsync();
            return Results.Ok(new
            {
                design = new { d.Id, d.DocumentId, d.Title, d.Category, d.Description, d.RecordPrefix, d.Status, d.Rev, d.CurrentVersion, d.ReleasedAt, d.ApprovedByName, d.LibraryKey, d.CreatedAt, d.CreatedByName, d.UpdatedAt, d.UpdatedByName },
                definition = JsonDocument.Parse(d.DraftJson).RootElement,
                draftChanged = released is null || released != d.DraftJson,
                versions, entries,
            });
        }).RequireAny(Permissions.FormsView);

        g.MapPost("", async (DesignSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            FormDefinition def = Blank();
            if (Clean(req.LibraryKey) is { } lk)
            {
                if (TemplateLibrary.Find(lk) is not { } lt) return Validate.Problem("That built-in template doesn't exist.");
                def = FormDefinitions.Parse(FormDefinitions.Serialize(lt.Definition));
            }
            return await CreateDesign(req, def, db, current, audit);
        }).RequireAny(Permissions.FormsManage);

        g.MapPut("/{id:guid}", async (Guid id, DesignSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var d = await db.FormDesigns.FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            if (Check(req) is { } err) return Validate.Problem(err);
            var key = req.Title.Trim().ToLowerInvariant();
            if (await db.FormDesigns.AnyAsync(x => x.TitleKey == key && x.Id != id)) return Validate.Problem("Another built form already has that title.", 409);
            var docId = Clean(req.DocumentId)?.ToUpperInvariant();
            if (docId is not null && await db.FormDesigns.AnyAsync(x => x.DocumentId == docId && x.Id != id)) return Validate.Problem("Another form already has that Document ID.", 409);
            d.Title = req.Title.Trim(); d.TitleKey = key; d.DocumentId = docId; d.Category = Clean(req.Category); d.Description = Clean(req.Description);
            d.RecordPrefix = Clean(req.RecordPrefix)?.ToUpperInvariant();
            d.UpdatedAt = DateTime.UtcNow; d.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "form-design", id.ToString(), $"Edited built form {d.Title}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.FormsManage);

        // The designer saves the whole working definition. Released versions are never touched.
        g.MapPut("/{id:guid}/definition", async (Guid id, DefinitionSave req, TorqdDb db, CurrentUser current) =>
        {
            var d = await db.FormDesigns.FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            if (d.Status == DesignStatus.Retired) return Validate.Problem("This form is retired. Restore it to change it.", 409);
            FormDefinition def;
            try { def = FormDefinitions.Parse(req.Definition.GetRawText()); }
            catch (FormulaException e) { return Validate.Problem(e.Message); }
            d.DraftJson = FormDefinitions.Serialize(def);
            d.UpdatedAt = DateTime.UtcNow; d.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            return Results.Ok(new { definition = JsonDocument.Parse(d.DraftJson).RootElement });
        }).RequireAny(Permissions.FormsManage);

        // Release: the working definition becomes a new numbered version with the Rev the person releasing types (it may stay the same), signed by them.
        g.MapPost("/{id:guid}/release", async (Guid id, ReleaseRequest req, TorqdDb db, CurrentUser current, AuditTrail audit, Microsoft.AspNetCore.Identity.IPasswordHasher<User> hasher) =>
        {
            var d = await db.FormDesigns.FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            if (d.Status == DesignStatus.Retired) return Validate.Problem("This form is retired. Restore it before releasing.", 409);
            var me = (await current.GetAsync())!;
            if (string.IsNullOrEmpty(req.Password) || hasher.VerifyHashedPassword(me, me.PasswordHash, req.Password) == Microsoft.AspNetCore.Identity.PasswordVerificationResult.Failed)
                return Validate.Problem("Enter your own password to release.", 401);
            var rev = (req.Rev ?? "").Trim().ToUpperInvariant();
            var change = (req.ChangeDescription ?? "").Trim();
            var problems = FormatRules.ReleaseProblems(d, FormDefinitions.Parse(d.DraftJson), rev, change);
            if (problems.Count > 0) return Validate.Problem(string.Join(" ", problems));
            var v = new FormDesignVersion
            {
                DesignId = id, Number = d.CurrentVersion + 1, DocumentId = d.DocumentId!, Rev = rev, Title = d.Title, DefinitionJson = d.DraftJson,
                ChangeDescription = change, ApprovedByName = me.DisplayName, ApprovedByUserId = me.Id,
            };
            db.FormDesignVersions.Add(v);
            d.CurrentVersion = v.Number; d.Rev = rev; d.Status = DesignStatus.Released; d.ReleasedAt = v.ReleasedAt; d.ApprovedByName = me.DisplayName;
            d.UpdatedAt = DateTime.UtcNow; d.UpdatedByName = me.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("release", "form-design", id.ToString(), $"Released {d.DocumentId} Rev {rev} {d.Title}");
            return Results.Ok(new { version = v.Number, rev });
        }).RequireAny(Permissions.FormsManage);

        g.MapGet("/{id:guid}/check", async (Guid id, string? rev, TorqdDb db) =>
        {
            var d = await db.FormDesigns.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            var def = FormDefinitions.Parse(d.DraftJson);
            return Results.Ok(new { problems = FormatRules.ReleaseProblems(d, def, (rev ?? "").Trim().ToUpperInvariant(), "-") });
        }).RequireAny(Permissions.FormsView);

        g.MapPost("/{id:guid}/retire", (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) => SetStatus(id, db, current, audit, retire: true)).RequireAny(Permissions.FormsManage);
        g.MapPost("/{id:guid}/restore", (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) => SetStatus(id, db, current, audit, retire: false)).RequireAny(Permissions.FormsManage);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var d = await db.FormDesigns.FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            if (await db.FormEntries.AnyAsync(e => e.DesignId == id)) return Validate.Problem("This form has records. Retire it instead so they keep their form.", 409);
            db.FormDesigns.Remove(d);
            await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "form-design", id.ToString(), $"Deleted built form {d.Title}");
            return Results.NoContent();
        }).RequireAny(Permissions.FormsManage);

        g.MapGet("/{id:guid}/versions/{n:int}", async (Guid id, int n, TorqdDb db) =>
        {
            var v = await db.FormDesignVersions.AsNoTracking().FirstOrDefaultAsync(x => x.DesignId == id && x.Number == n);
            if (v is null) return Results.NotFound();
            return Results.Ok(new { v.Number, v.DocumentId, v.Rev, v.Title, v.ChangeDescription, v.ReleasedAt, v.ApprovedByName, definition = JsonDocument.Parse(v.DefinitionJson).RootElement });
        }).RequireAny(Permissions.FormsView);

        // ---------- Records ----------
        g.MapGet("/entries", async (Guid? designId, string? status, string? q, TorqdDb db) =>
        {
            var e = db.FormEntries.AsNoTracking().AsQueryable();
            if (designId is { } did) e = e.Where(x => x.DesignId == did);
            if (!string.IsNullOrWhiteSpace(status)) e = e.Where(x => x.Status == status);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{SystemEndpoints.EscapeLike(q.Trim())}%";
                e = e.Where(x => EF.Functions.ILike(x.RecordNo, like, "\\") || EF.Functions.ILike(x.Reference ?? "", like, "\\"));
            }
            return Results.Ok(await EntryRows(db, e).Take(500).ToListAsync());
        }).RequireAny(Permissions.FormsView);

        g.MapPost("/{id:guid}/entries", async (Guid id, EntryStart req, TorqdDb db, CurrentUser current) =>
        {
            var d = await db.FormDesigns.FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            if (d.Status != DesignStatus.Released || d.CurrentVersion == 0) return Validate.Problem("Release this form before filling it.", 409);
            if ((req.Reference?.Length ?? 0) > 200) return Validate.Problem("The reference is too long.");
            if (req.WorkOrderId is { } w && !await db.WorkOrders.AnyAsync(x => x.Id == w && WoStatus.Open.Contains(x.Status))) return Validate.Problem("That work order isn't open.");
            if (req.PartId is { } p && !await db.Parts.AnyAsync(x => x.Id == p)) return Validate.Problem("That part doesn't exist.");
            if (req.DrawingId is { } dw && !await db.Drawings.AnyAsync(x => x.Id == dw)) return Validate.Problem("That drawing doesn't exist.");
            var v = await db.FormDesignVersions.FirstAsync(x => x.DesignId == id && x.Number == d.CurrentVersion);
            var me = (await current.GetAsync())?.DisplayName;
            var prefix = (d.RecordPrefix ?? d.DocumentId ?? "REC").ToUpperInvariant();
            var year = DateTime.UtcNow.Year;
            var def = FormDefinitions.Parse(v.DefinitionJson);
            var values = await Prefill.ValuesAsync(db, def, req.WorkOrderId, req.PartId, req.DrawingId);
            for (var attempt = 0; ; attempt++)
            {
                var seq = (await db.FormEntries.Where(x => x.RecordPrefix == prefix && x.Year == year).MaxAsync(x => (int?)x.Seq) ?? 0) + 1;
                var entry = new FormEntry
                {
                    DesignId = id, VersionId = v.Id, RecordPrefix = prefix, Year = year, Seq = seq, RecordNo = $"{prefix}-{year}-{seq:000}",
                    WorkOrderId = req.WorkOrderId, PartId = req.PartId, DrawingId = req.DrawingId, Reference = Clean(req.Reference),
                    DataJson = JsonSerializer.Serialize(values), CreatedByName = me, UpdatedByName = me,
                };
                db.FormEntries.Add(entry);
                db.FormEntryEvents.Add(new FormEntryEvent { EntryId = entry.Id, UserName = me, Action = "Started", Detail = $"From {v.DocumentId} Rev {v.Rev}" });
                try { await db.SaveChangesAsync(); return Results.Created($"/api/forms/built/entries/{entry.Id}", new { id = entry.Id, entry.RecordNo }); }
                catch (DbUpdateException) when (attempt < 3) { db.ChangeTracker.Clear(); }
            }
        }).RequireAny(Permissions.FormsFill);

        g.MapGet("/entries/{id:guid}", async (Guid id, TorqdDb db) =>
        {
            var e = await db.FormEntries.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (e is null) return Results.NotFound();
            return Results.Ok(await EntryDetail(db, e));
        }).RequireAny(Permissions.FormsView);

        // Shows calculated values and problems for what's on screen, without saving anything.
        g.MapPost("/entries/{id:guid}/compute", async (Guid id, EntrySave req, TorqdDb db) =>
        {
            var e = await db.FormEntries.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (e is null) return Results.NotFound();
            var def = await DefinitionOf(db, e);
            try { return Results.Ok(new { values = FormDefinitions.Apply(def, req.Values, false), error = (string?)null }); }
            catch (FormulaException x) { return Results.Ok(new { values = (Dictionary<string, string?>?)null, error = x.Message }); }
        }).RequireAny(Permissions.FormsFill, Permissions.FormsView);

        g.MapPut("/entries/{id:guid}", async (Guid id, EntrySave req, TorqdDb db, CurrentUser current) =>
        {
            var e = await db.FormEntries.FirstOrDefaultAsync(x => x.Id == id);
            if (e is null) return Results.NotFound();
            if (e.LockedAt is not null) return Validate.Problem(RecordLock.Message, 409);
            if (e.Status != FilledStatus.Draft) return Validate.Problem($"This record is {e.Status.ToLowerInvariant()}. Reopen it to change it.", 409);
            if ((req.Reference?.Length ?? 0) > 200) return Validate.Problem("The reference is too long.");
            if (StaleSave.IfStale(req.UpdatedAt, e.UpdatedAt) is { } stale) return stale;
            var def = await DefinitionOf(db, e);
            Dictionary<string, string?> values;
            try { values = FormDefinitions.Apply(def, req.Values, false); }
            catch (FormulaException x) { return Validate.Problem(x.Message); }
            var me = (await current.GetAsync())?.DisplayName;
            e.DataJson = JsonSerializer.Serialize(values); e.Reference = Clean(req.Reference);
            e.UpdatedAt = DateTime.UtcNow; e.UpdatedByName = me;
            db.FormEntryEvents.Add(new FormEntryEvent { EntryId = e.Id, UserName = me, Action = "Saved" });
            await db.SaveChangesAsync();
            return Results.Ok(await EntryDetail(db, e));
        }).RequireAny(Permissions.FormsFill);

        g.MapPost("/entries/{id:guid}/submit", async (Guid id, TorqdDb db, CurrentUser current) =>
        {
            var e = await db.FormEntries.FirstOrDefaultAsync(x => x.Id == id);
            if (e is null) return Results.NotFound();
            if (e.LockedAt is not null) return Validate.Problem(RecordLock.Message, 409);
            if (e.Status != FilledStatus.Draft) return Validate.Problem("Only a draft can be submitted.", 409);
            var def = await DefinitionOf(db, e);
            try { FormDefinitions.Apply(def, Values(e), true); }
            catch (FormulaException x) { return Validate.Problem(x.Message); }
            var me = (await current.GetAsync())?.DisplayName;
            e.Status = FilledStatus.Submitted; e.SubmittedAt = DateTime.UtcNow; e.SubmittedByName = me; e.UpdatedAt = DateTime.UtcNow; e.UpdatedByName = me;
            if (await db.FormDesigns.FirstOrDefaultAsync(d => d.Id == e.DesignId) is { } design && RecordLock.AppliesTo(design)) await RecordLock.LockEntryAsync(db, e, me);
            db.FormEntryEvents.Add(new FormEntryEvent { EntryId = e.Id, UserName = me, Action = "Submitted" });
            await db.SaveChangesAsync();
            return Results.Ok(await EntryDetail(db, e));
        }).RequireAny(Permissions.FormsFill);

        // Signing: after submit, each signature line is signed by a person with their password and their name as it is in TORQ'D.
        // Reviewer and approver lines need the sign-off permission; a line can require a different person from earlier lines.
        // When every required line is signed the record is Signed off.
        g.MapPost("/entries/{id:guid}/sign", async (Guid id, SignRequest req, TorqdDb db, CurrentUser current, Microsoft.AspNetCore.Identity.IPasswordHasher<User> hasher) =>
        {
            var e = await db.FormEntries.FirstOrDefaultAsync(x => x.Id == id);
            if (e is null) return Results.NotFound();
            if (e.LockedAt is not null) return Validate.Problem(RecordLock.Message, 409);
            if (e.Status == FilledStatus.Draft) return Validate.Problem("Submit the record before signing it.", 409);
            if (e.Status == FilledStatus.SignedOff) return Validate.Problem("This record is already signed off.", 409);
            var def = await DefinitionOf(db, e);
            // A form with no required signature lines is signed off by the person who did the work with one "Completed by" sign-off.
            var completion = req.BlockKey == CompletedBlock.Key && !def.Signatures.Any(b => b.Required);
            var block = completion ? CompletedBlock : def.Signatures.FirstOrDefault(b => b.Key == req.BlockKey);
            if (block is null) return Validate.Problem("That signature line isn't on this form.");
            var me = (await current.GetAsync())!;
            if (block.Role is "reviewed" or "approved" or "verified" && !await current.HasAsync(Permissions.FormsSignOff))
                return Validate.Problem($"Signing as {block.Label} needs the forms sign-off permission.", 403);
            if (string.IsNullOrEmpty(req.Password) || hasher.VerifyHashedPassword(me, me.PasswordHash, req.Password) == Microsoft.AspNetCore.Identity.PasswordVerificationResult.Failed)
                return Validate.Problem("Enter your own password to sign.", 401);
            if (!string.Equals((req.Signature ?? "").Trim(), me.DisplayName.Trim(), StringComparison.OrdinalIgnoreCase))
                return Validate.Problem($"Type your name exactly as it is in TORQ'D ({me.DisplayName}) to sign.");
            var signed = await db.FormEntrySignatures.Where(x => x.EntryId == id).ToListAsync();
            if (signed.Any(x => x.BlockKey == block.Key)) return Validate.Problem($"{block.Label} is already signed.", 409);
            if (block.DistinctFrom is { Count: > 0 } other && signed.Any(x => other.Contains(x.BlockKey) && x.SignedByUserId == me.Id))
                return Validate.Problem($"{block.Label} must be signed by someone other than the person who signed {string.Join(", ", def.Signatures.Where(b => other.Contains(b.Key)).Select(b => b.Label))}.", 409);
            db.FormEntrySignatures.Add(new FormEntrySignature { EntryId = id, BlockKey = block.Key, Label = block.Label, Meaning = block.Meaning, SignedByUserId = me.Id, SignedByName = me.DisplayName });
            db.FormEntryEvents.Add(new FormEntryEvent { EntryId = id, UserName = me.DisplayName, Action = "Signed", Detail = $"{block.Label}: {block.Meaning}" });
            var done = signed.Select(x => x.BlockKey).Append(block.Key).ToHashSet();
            if (completion || (def.Signatures.Any(b => b.Required) && def.Signatures.Where(b => b.Required).All(b => done.Contains(b.Key))))
            {
                e.Status = FilledStatus.SignedOff; e.SignedOffAt = DateTime.UtcNow;
                db.FormEntryEvents.Add(new FormEntryEvent { EntryId = id, UserName = me.DisplayName, Action = "Signed off", Detail = completion ? $"Completed by {me.DisplayName}" : "Every required signature is in" });
            }
            e.UpdatedAt = DateTime.UtcNow; e.UpdatedByName = me.DisplayName;
            await db.SaveChangesAsync();
            return Results.Ok(await EntryDetail(db, e));
        }).RequireAny(Permissions.FormsFill, Permissions.FormsSignOff);

        // Reopening puts the record back to Draft and clears its signatures, so it is signed again after the change.
        g.MapPost("/entries/{id:guid}/reopen", async (Guid id, TorqdDb db, CurrentUser current) =>
        {
            var e = await db.FormEntries.FirstOrDefaultAsync(x => x.Id == id);
            if (e is null) return Results.NotFound();
            if (e.LockedAt is not null) return Validate.Problem(RecordLock.Message, 409);
            if (e.Status == FilledStatus.Draft) return Validate.Problem("This record is already a draft.", 409);
            var me = (await current.GetAsync())?.DisplayName;
            var signs = await db.FormEntrySignatures.Where(s => s.EntryId == id).ToListAsync();
            db.FormEntrySignatures.RemoveRange(signs);
            e.Status = FilledStatus.Draft; e.SubmittedAt = null; e.SubmittedByName = null; e.SignedOffAt = null; e.UpdatedAt = DateTime.UtcNow; e.UpdatedByName = me;
            db.FormEntryEvents.Add(new FormEntryEvent { EntryId = e.Id, UserName = me, Action = "Reopened", Detail = signs.Count > 0 ? $"Cleared {signs.Count} signature{(signs.Count == 1 ? "" : "s")}" : null });
            await db.SaveChangesAsync();
            return Results.Ok(await EntryDetail(db, e));
        }).RequireAny(Permissions.FormsSignOff);

        // Attachment and photo fields: files kept with the record (stored as the record's own files).
        g.MapPost("/entries/{id:guid}/files", async (Guid id, HttpRequest request, TorqdDb db, Files.FileService files, CurrentUser current, CancellationToken ct) =>
        {
            var e = await db.FormEntries.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (e is null) return Results.NotFound();
            if (e.LockedAt is not null) return Validate.Problem(RecordLock.Message, 409);
            if (e.Status != FilledStatus.Draft) return Validate.Problem($"This record is {e.Status.ToLowerInvariant()}. Reopen it to change it.", 409);
            if (!request.HasFormContentType || (await request.ReadFormAsync(ct)).Files.GetFile("file") is not { } up) return Validate.Problem("Choose a file.");
            await using var s = up.OpenReadStream();
            var me = await Files.FileEndpoints.ActorAsync(current);
            var r = await files.AddOwnedAsync(FileScope.Entry, id, null, Path.GetFileName(up.FileName), s, me, $"Attached to {e.RecordNo}", ct);
            if (r.File is null) return Validate.Problem(r.Message ?? "Couldn't attach it.", r.Outcome == "conflict" ? 409 : 400);
            db.FormEntryEvents.Add(new FormEntryEvent { EntryId = id, UserName = me.Name, Action = "Attached", Detail = r.File.Name });
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { id = r.File.Id, name = r.File.Name });
        }).RequireAny(Permissions.FormsFill);

        g.MapGet("/entries/{id:guid}/files/{fileId:guid}", async (Guid id, Guid fileId, TorqdDb db, Files.IFileStore store, CancellationToken ct) =>
        {
            var f = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == fileId && x.Scope == FileScope.Entry && x.OwnerId == id, ct);
            if (f is null) return Results.NotFound();
            var v = await db.FileVersions.AsNoTracking().FirstAsync(x => x.FileId == f.Id && x.Number == f.CurrentVersion, ct);
            return Results.File(await store.OpenReadAsync(v.StorageKey, ct), f.ContentType, f.Name);
        }).RequireAny(Permissions.FormsView);

        g.MapDelete("/entries/{id:guid}", async (Guid id, TorqdDb db, Files.FileService files, AuditTrail audit, CancellationToken ct) =>
        {
            var e = await db.FormEntries.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (e is null) return Results.NotFound();
            if (e.LockedAt is not null) return Validate.Problem(RecordLock.Message, 409);
            var attached = await db.Files.Where(f => f.Scope == FileScope.Entry && f.OwnerId == id).ToListAsync(ct);
            db.FormEntries.Remove(e);
            await db.SaveChangesAsync(ct);
            foreach (var f in attached) await files.DeleteFileAsync(f, ct);
            await audit.RecordAsync("delete", "form-entry", id.ToString(), $"Deleted record {e.RecordNo}");
            return Results.NoContent();
        }).RequireAny(Permissions.FormsDelete);
    }

    /// <summary>The single sign-off used when a form has no required signature lines: the person who did the work signs it as completed.</summary>
    internal static readonly SignatureBlock CompletedBlock = new() { Key = "__completed", Label = "Completed by", Meaning = "Completed", Role = "performed", Required = true };

    /// <summary>Starts a draft design from a definition (blank, a library template copy or a converted Excel form).</summary>
    internal static async Task<IResult> CreateDesign(DesignSave req, FormDefinition def, TorqdDb db, CurrentUser current, AuditTrail audit)
    {
        if (Check(req) is { } err) return Validate.Problem(err);
        var key = req.Title.Trim().ToLowerInvariant();
        if (await db.FormDesigns.AnyAsync(x => x.TitleKey == key)) return Validate.Problem("A built form with that title already exists.", 409);
        var docId = Clean(req.DocumentId)?.ToUpperInvariant();
        if (docId is not null && await db.FormDesigns.AnyAsync(x => x.DocumentId == docId)) return Validate.Problem("Another form already has that Document ID.", 409);
        var me = (await current.GetAsync())?.DisplayName;
        var d = new FormDesign
        {
            Title = req.Title.Trim(), TitleKey = key, DocumentId = docId, Category = Clean(req.Category), Description = Clean(req.Description),
            RecordPrefix = Clean(req.RecordPrefix)?.ToUpperInvariant(), LibraryKey = Clean(req.LibraryKey), DraftJson = FormDefinitions.Serialize(def),
            SortOrder = (await db.FormDesigns.MaxAsync(x => (int?)x.SortOrder) ?? 0) + 1, CreatedByName = me, UpdatedByName = me,
        };
        db.FormDesigns.Add(d);
        await db.SaveChangesAsync();
        await audit.RecordAsync("create", "form-design", d.Id.ToString(), $"Started built form {d.Title}");
        return Results.Created($"/api/forms/built/{d.Id}", new { id = d.Id });
    }

    static FormDefinition Blank() => FormDefinitions.Parse("""{"schemaVersion":2,"sections":[{"key":"sec_1","title":"Details","columns":2}],"fields":[{"key":"field_1","label":"New field","type":"text","section":"sec_1"}]}""");

    static async Task<IResult> SetStatus(Guid id, TorqdDb db, CurrentUser current, AuditTrail audit, bool retire)
    {
        var d = await db.FormDesigns.FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return Results.NotFound();
        d.Status = retire ? DesignStatus.Retired : d.CurrentVersion > 0 ? DesignStatus.Released : DesignStatus.Draft;
        d.UpdatedAt = DateTime.UtcNow; d.UpdatedByName = (await current.GetAsync())?.DisplayName;
        await db.SaveChangesAsync();
        await audit.RecordAsync(retire ? "retire" : "restore", "form-design", id.ToString(), $"{(retire ? "Retired" : "Restored")} built form {d.Title}");
        return Results.Ok(new { id, d.Status });
    }

    static string? Check(DesignSave r) =>
        Validate.Required(r.Title, "Title", 255)
        ?? ((r.DocumentId?.Trim().Length ?? 0) > 40 ? "The Document ID is too long." : null)
        ?? ((r.Category?.Length ?? 0) > 120 ? "The category is too long." : null)
        ?? ((r.Description?.Length ?? 0) > 1000 ? "The description is too long." : null)
        ?? ((r.RecordPrefix?.Trim().Length ?? 0) > 20 ? "The record prefix is too long." : null);

    internal static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    internal static Dictionary<string, string?> Values(FormEntry e) => JsonSerializer.Deserialize<Dictionary<string, string?>>(e.DataJson) ?? [];

    internal static async Task<FormDefinition> DefinitionOf(TorqdDb db, FormEntry e) =>
        FormDefinitions.Parse(await db.FormDesignVersions.Where(v => v.Id == e.VersionId).Select(v => v.DefinitionJson).FirstAsync());

    static IQueryable<object> EntryRows(TorqdDb db, IQueryable<FormEntry> q) =>
        q.OrderByDescending(e => e.UpdatedAt).Select(e => (object)new
        {
            e.Id, e.RecordNo, e.Reference, e.Status, e.DesignId, e.CreatedAt, e.CreatedByName, e.UpdatedAt, e.UpdatedByName, e.SubmittedAt, e.SignedOffAt,
            title = db.FormDesignVersions.Where(v => v.Id == e.VersionId).Select(v => v.Title).FirstOrDefault(),
            documentId = db.FormDesignVersions.Where(v => v.Id == e.VersionId).Select(v => v.DocumentId).FirstOrDefault(),
            rev = db.FormDesignVersions.Where(v => v.Id == e.VersionId).Select(v => v.Rev).FirstOrDefault(),
            workOrder = db.WorkOrders.Where(w => w.Id == e.WorkOrderId).Select(w => w.Number).FirstOrDefault(),
            part = db.Parts.Where(p => p.Id == e.PartId).Select(p => p.PartNumber).FirstOrDefault(),
        });

    internal static async Task<object> EntryDetail(TorqdDb db, FormEntry e)
    {
        var v = await db.FormDesignVersions.AsNoTracking().FirstAsync(x => x.Id == e.VersionId);
        var history = await db.FormDesignVersions.AsNoTracking().Where(x => x.DesignId == e.DesignId && x.Number <= v.Number).OrderBy(x => x.Number)
            .Select(x => new { x.Rev, x.ReleasedAt, x.ChangeDescription, x.ApprovedByName }).ToListAsync();
        var signatures = await db.FormEntrySignatures.AsNoTracking().Where(s => s.EntryId == e.Id).OrderBy(s => s.SignedAt)
            .Select(s => new { s.BlockKey, s.Label, s.Meaning, s.SignedByName, s.SignedAt }).ToListAsync();
        var events = await db.FormEntryEvents.AsNoTracking().Where(x => x.EntryId == e.Id).OrderByDescending(x => x.At).Take(200)
            .Select(x => new { x.At, x.UserName, x.Action, x.Detail }).ToListAsync();
        var wo = e.WorkOrderId is { } w ? await db.WorkOrders.AsNoTracking().Where(x => x.Id == w).Select(x => new { x.Id, x.Number, x.Title }).FirstOrDefaultAsync() : null;
        var part = e.PartId is { } p ? await db.Parts.AsNoTracking().Where(x => x.Id == p).Select(x => new { x.Id, number = x.PartNumber }).FirstOrDefaultAsync() : null;
        var drawing = e.DrawingId is { } dw ? await db.Drawings.AsNoTracking().Where(x => x.Id == dw).Select(x => new { x.Id, number = x.DrawingNumber }).FirstOrDefaultAsync() : null;
        var attached = await db.Files.AsNoTracking().Where(f => f.Scope == FileScope.Entry && f.OwnerId == e.Id).OrderBy(f => f.NameKey).Select(f => new { f.Id, f.Name }).ToListAsync();
        return new
        {
            files = attached,
            entry = new { e.Id, e.RecordNo, e.Reference, e.Status, e.DesignId, e.CreatedAt, e.CreatedByName, e.UpdatedAt, e.UpdatedByName, e.SubmittedAt, e.SubmittedByName, e.SignedOffAt },
            header = new { v.DocumentId, v.Rev, v.Title, date = v.ReleasedAt, approvedBy = v.ApprovedByName, version = v.Number },
            definition = JsonDocument.Parse(v.DefinitionJson).RootElement,
            values = Values(e), signatures, revisionHistory = history, events, workOrder = wo, part, drawing,
        };
    }
}
