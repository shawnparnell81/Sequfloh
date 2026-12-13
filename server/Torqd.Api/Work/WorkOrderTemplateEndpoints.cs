using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;

namespace Torqd.Api.Work;

public record WoTemplateSave(string Name, Guid TypeId, string? Title, Guid? PartId, string? PartNumber, string? Customer, int? Quantity, string? Notes,
    string? Priority, bool SignOffRequired, bool Include8D, Guid? WorkInstructionId, Guid? ValidationFormId, List<WoPartLine>? Parts);

/// <summary>Saved starting points for the New order form. A template never creates an order on its own.</summary>
public static class WorkOrderTemplateEndpoints
{
    public static void MapWorkOrderTemplates(this WebApplication app)
    {
        var g = app.MapGroup("/api/wo-templates");

        g.MapGet("", async (TorqdDb db) => Results.Ok(await (
            from t in db.WorkOrderTemplates.AsNoTracking()
            join ty in db.WorkOrderTypes.AsNoTracking() on t.TypeId equals ty.Id
            where ty.IsActive
            orderby t.NameKey
            select new { t.Id, t.Name, t.TypeId, typeName = ty.Name, t.Title, t.PartNumber, t.CreatedById, t.CreatedByName }).ToListAsync()))
            .RequireAny(Permissions.WoCreate);

        g.MapGet("/{id:guid}", async (Guid id, TorqdDb db, CurrentUser current) =>
        {
            var t = await db.WorkOrderTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (t is null) return Results.NotFound();
            object? part = null;
            if (t.PartId is { } pid && await current.HasAsync(Permissions.WoView) && await db.Parts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pid) is { } p)
            {
                var dwgs = (await WorkOrderEndpoints.DrawingsForPartsAsync(db, [p.Id])).GetValueOrDefault(p.Id) ?? [];
                var lineName = await db.ProductLines.Where(l => l.Id == p.ProductLineId).Select(l => l.Name).FirstOrDefaultAsync();
                var alias = t.PartNumber is { } n && !string.Equals(n, p.PartNumber, StringComparison.OrdinalIgnoreCase);
                part = new
                {
                    p.Id, partNumber = alias ? t.PartNumber : p.PartNumber, masterPartNumber = alias ? p.PartNumber : null, p.Description, p.Customer, p.ProductLineId, lineName,
                    drawing = dwgs.Count == 0 ? null : dwgs[0], drawings = dwgs,
                };
            }
            var releasedOnly = await MoreSettings.OnAsync(db, "releasedInstructionsOnly");
            var wiId = t.WorkInstructionId is { } wid && await db.WorkInstructions.AnyAsync(x => x.Id == wid && (releasedOnly ? x.Status == WiStatus.Released : x.Status != WiStatus.Archived)) ? t.WorkInstructionId : null;
            var formId = t.ValidationFormId is { } vf && await db.FormTemplates.AnyAsync(x => x.Id == vf && !x.IsRetired) ? t.ValidationFormId : null;
            var parts = t.PartsJson is null ? [] : JsonSerializer.Deserialize<List<WoPartLine>>(t.PartsJson) ?? [];
            return Results.Ok(new
            {
                t.Id, t.Name, t.TypeId, t.Title, part, t.PartNumber, t.Customer, t.Quantity, t.Notes, t.Priority, t.SignOffRequired, t.Include8D,
                workInstructionId = wiId, validationFormId = formId, parts,
            });
        }).RequireAny(Permissions.WoCreate);

        g.MapPost("", async (WoTemplateSave r, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            if (Validate.Required(r.Name, "Template name", 120) is { } nerr) return Validate.Problem(nerr);
            var key = r.Name.Trim().ToLowerInvariant();
            if (await db.WorkOrderTemplates.AnyAsync(x => x.NameKey == key)) return Validate.Problem("A template with that name already exists. Pick another name or delete the old one.", 409);
            var type = await db.WorkOrderTypes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == r.TypeId);
            if (type is null) return Validate.Problem("Pick a work order type.");
            if ((r.Title?.Trim().Length ?? 0) > 300) return Validate.Problem("The description is too long.");
            if ((r.Notes?.Length ?? 0) > 4000 || (r.Customer?.Trim().Length ?? 0) > 200 || (r.PartNumber?.Trim().Length ?? 0) > 100) return Validate.Problem("A field is too long.");
            if (r.Quantity is < 0) return Validate.Problem("Quantity can't be negative.");
            if (r.PartId is { } pid && !await db.Parts.AnyAsync(p => p.Id == pid)) return Validate.Problem("That part isn't in the Part Master.");
            if (await InspectionEndpoints.CheckPriorityAsync(db, r.Priority) is { } prErr) return Validate.Problem(prErr);
            var repair = type.Kind == WoKind.Repair;
            var lines = repair ? r.Parts : null;
            if (WorkOrderEndpoints.CheckLines(lines) is { } lerr) return Validate.Problem(lerr);
            if (repair && r.WorkInstructionId is { } wid && !await db.WorkInstructions.AnyAsync(w => w.Id == wid)) return Validate.Problem("That work instruction isn't available.");
            var me = (await current.GetAsync())!;
            var t = new WorkOrderTemplate
            {
                Name = r.Name.Trim(), NameKey = key, TypeId = type.Id, Title = r.Title?.Trim() ?? "",
                PartId = r.PartId, PartNumber = r.PartId is null ? null : r.PartNumber?.Trim(),
                Customer = string.IsNullOrWhiteSpace(r.Customer) ? null : r.Customer.Trim(), Quantity = r.Quantity,
                Notes = string.IsNullOrWhiteSpace(r.Notes) ? null : r.Notes.Trim(),
                Priority = string.IsNullOrWhiteSpace(r.Priority) ? "Normal" : r.Priority.Trim(),
                SignOffRequired = r.SignOffRequired, Include8D = type.Kind != WoKind.Fai && r.Include8D,
                WorkInstructionId = repair ? r.WorkInstructionId : null, ValidationFormId = type.Kind == WoKind.Fai ? r.ValidationFormId : null,
                PartsJson = lines is { Count: > 0 } ? JsonSerializer.Serialize(lines) : null,
                CreatedById = me.Id, CreatedByName = me.DisplayName,
            };
            db.WorkOrderTemplates.Add(t);
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "work-order-template", t.Id.ToString(), $"Saved work order template {t.Name}");
            return Results.Created($"/api/wo-templates/{t.Id}", new { t.Id, t.Name });
        }).RequireAny(Permissions.WoCreate);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var t = await db.WorkOrderTemplates.FirstOrDefaultAsync(x => x.Id == id);
            if (t is null) return Results.NotFound();
            var me = (await current.GetAsync())!;
            if (t.CreatedById != me.Id && !(await current.PermissionsAsync()).Contains(Permissions.WoTypes))
                return Validate.Problem("Only the person who saved this template, or someone who manages work order types, can delete it.", 403);
            db.WorkOrderTemplates.Remove(t);
            await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "work-order-template", id.ToString(), $"Deleted work order template {t.Name}");
            return Results.NoContent();
        }).RequireAny(Permissions.WoCreate);
    }
}
