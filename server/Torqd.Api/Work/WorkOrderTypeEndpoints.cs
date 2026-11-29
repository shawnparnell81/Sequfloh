using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;

namespace Torqd.Api.Work;

public record WoTypeSave(string Name, string Prefix, string Kind, string Color, bool IsActive, int NextNumber);
public record WoSettingsSave(Guid? ValidationFolderId);

/// <summary>Admin: work order types (names, prefixes, numbers, on/off) and where validation forms are kept.</summary>
public static class WorkOrderTypeEndpoints
{
    public const string ValidationFolderKey = "wo.validationFolderId";
    public static readonly string[] Colors = ["orange", "yellow", "green", "blue", "red", "violet", "ink"];

    public static void MapWorkOrderTypes(this WebApplication app)
    {
        var g = app.MapGroup("/api/wo-types");

        g.MapGet("", async (TorqdDb db) => Results.Ok(await db.WorkOrderTypes.AsNoTracking().OrderBy(t => t.SortOrder).ThenBy(t => t.NameKey)
            .Select(t => new { t.Id, t.Name, t.Prefix, t.Kind, t.Color, t.IsActive, t.SortOrder, t.NextNumber, orders = db.WorkOrders.Count(w => w.TypeId == t.Id) })
            .ToListAsync())).RequireAny(Permissions.WoView, Permissions.WoTypes);

        g.MapPost("", async (WoTypeSave req, TorqdDb db, AuditTrail audit) =>
        {
            if (Check(req) is { } err) return Validate.Problem(err);
            var t = new WorkOrderType { SortOrder = (await db.WorkOrderTypes.MaxAsync(x => (int?)x.SortOrder) ?? 0) + 1 };
            Apply(t, req);
            if (await Clash(db, t)) return Validate.Problem("Another type already uses that name or prefix.", 409);
            db.WorkOrderTypes.Add(t);
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "wo-type", t.Id.ToString(), $"Added work order type {t.Name}");
            return Results.Created($"/api/wo-types/{t.Id}", new { id = t.Id });
        }).RequireAny(Permissions.WoTypes);

        g.MapPut("/{id:guid}", async (Guid id, WoTypeSave req, TorqdDb db, AuditTrail audit) =>
        {
            var t = await db.WorkOrderTypes.FirstOrDefaultAsync(x => x.Id == id);
            if (t is null) return Results.NotFound();
            if (Check(req) is { } err) return Validate.Problem(err);
            var used = await db.WorkOrders.AnyAsync(w => w.TypeId == id);
            if (used && req.Kind != t.Kind) return Validate.Problem("This type already has orders, so its kind can't change. Add a new type instead.", 409);
            Apply(t, req);
            if (await Clash(db, t)) return Validate.Problem("Another type already uses that name or prefix.", 409);
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "wo-type", id.ToString(), $"Edited work order type {t.Name}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.WoTypes);

        g.MapPut("/order", async (List<Guid> ids, TorqdDb db) =>
        {
            var all = await db.WorkOrderTypes.ToListAsync();
            for (var i = 0; i < ids.Count; i++) if (all.FirstOrDefault(t => t.Id == ids[i]) is { } t) t.SortOrder = i + 1;
            await db.SaveChangesAsync();
            return Results.Ok();
        }).RequireAny(Permissions.WoTypes);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var t = await db.WorkOrderTypes.FirstOrDefaultAsync(x => x.Id == id);
            if (t is null) return Results.NotFound();
            if (await db.WorkOrders.AnyAsync(w => w.TypeId == id)) return Validate.Problem("This type has work orders. Turn it off instead so they keep their type.", 409);
            db.WorkOrderTypes.Remove(t);
            await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "wo-type", id.ToString(), $"Deleted work order type {t.Name}");
            return Results.NoContent();
        }).RequireAny(Permissions.WoTypes);

        // ---------- Settings: the Files folder that holds the blank validation forms ----------
        app.MapGet("/api/wo-settings", async (TorqdDb db) =>
        {
            var id = await ValidationFolderAsync(db);
            var name = id is { } f ? await db.Folders.Where(x => x.Id == f).Select(x => x.Name).FirstOrDefaultAsync() : null;
            return Results.Ok(new { validationFolderId = name is null ? null : id, validationFolderName = name });
        }).RequireAny(Permissions.WoView, Permissions.WoTypes);

        app.MapPut("/api/wo-settings", async (WoSettingsSave req, TorqdDb db, AuditTrail audit) =>
        {
            if (req.ValidationFolderId is { } f && !await db.Folders.AnyAsync(x => x.Id == f)) return Validate.Problem("That folder doesn't exist.");
            var s = await db.Settings.FirstOrDefaultAsync(x => x.Key == ValidationFolderKey);
            var value = req.ValidationFolderId?.ToString() ?? "";
            if (s is null) db.Settings.Add(new AppSetting { Key = ValidationFolderKey, Value = value }); else s.Value = value;
            await db.SaveChangesAsync();
            await audit.RecordAsync("setting", "wo", ValidationFolderKey, "Changed the validation forms folder");
            return Results.Ok(new { validationFolderId = req.ValidationFolderId });
        }).RequireAny(Permissions.WoTypes);
    }

    public static async Task<Guid?> ValidationFolderAsync(TorqdDb db) =>
        Guid.TryParse(await db.Settings.Where(x => x.Key == ValidationFolderKey).Select(x => x.Value).FirstOrDefaultAsync(), out var g) ? g : null;

    private static string? Check(WoTypeSave r) =>
        Validate.Required(r.Name, "Name", 80) ?? Validate.Required(r.Prefix, "Prefix", 20)
        ?? (r.Prefix.Trim().Any(c => char.IsWhiteSpace(c) || c is '/' or '\\' or '?' or '#' or '%') ? "Prefixes can't have spaces or / \\ ? # %." : null)
        ?? (WoKind.All.Contains(r.Kind) ? null : "Pick what the type is for.")
        ?? (Colors.Contains(r.Color) ? null : "Pick one of the colors.")
        ?? (r.NextNumber is < 1 or > 99_999_999 ? "The next number must be between 1 and 99,999,999." : null);

    private static void Apply(WorkOrderType t, WoTypeSave r)
    {
        t.Name = r.Name.Trim(); t.NameKey = t.Name.ToLowerInvariant();
        t.Prefix = r.Prefix.Trim(); t.PrefixKey = t.Prefix.ToUpperInvariant();
        t.Kind = r.Kind; t.Color = r.Color; t.IsActive = r.IsActive; t.NextNumber = r.NextNumber;
    }

    private static Task<bool> Clash(TorqdDb db, WorkOrderType t) =>
        db.WorkOrderTypes.AnyAsync(x => x.Id != t.Id && (x.NameKey == t.NameKey || x.PrefixKey == t.PrefixKey));
}
