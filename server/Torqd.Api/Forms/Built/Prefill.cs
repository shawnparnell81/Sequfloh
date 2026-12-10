using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;

namespace Torqd.Api.Forms.Built;

/// <summary>
/// Values a new record starts with when it is started from a part, a drawing or a work order. Only fields the designer pointed at a TORQ'D
/// value ("Fill from"), plus part, customer and product-line fields, are filled, and only with what TORQ'D actually holds. Blanks stay blank.
/// Nothing here writes to the part, drawing or work order.
/// </summary>
public static class Prefill
{
    public static async Task<Dictionary<string, string?>> ValuesAsync(TorqdDb db, FormDefinition def, Guid? workOrderId, Guid? partId, Guid? drawingId)
    {
        var src = new Dictionary<string, string?>(StringComparer.Ordinal);
        WorkOrder? wo = workOrderId is { } w ? await db.WorkOrders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == w) : null;
        if (wo is not null)
        {
            src["wo.number"] = wo.Number; src["wo.title"] = wo.Title;
            src["wo.type"] = await db.WorkOrderTypes.Where(t => t.Id == wo.TypeId).Select(t => t.Name).FirstOrDefaultAsync();
            partId ??= wo.PartId; drawingId ??= wo.DrawingId;
        }
        var part = partId is { } p ? await db.Parts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == p) : null;
        if (part is not null)
        {
            src["part.number"] = part.PartNumber; src["part.description"] = part.Description; src["part.upc"] = part.Upc; src["part.customer"] = part.Customer;
            src["part.drawingNumber"] = part.DrawingNumber;
            src["part.productLine"] = await db.ProductLines.Where(l => l.Id == part.ProductLineId).Select(l => l.Name).FirstOrDefaultAsync();
            if (await db.PartAssemblies.AsNoTracking().FirstOrDefaultAsync(a => a.PartId == part.Id) is { } a)
            {
                src["assembly.oreillyPn"] = a.OreillyPn; src["assembly.napaPn"] = a.NapaPn; src["assembly.napaCaPn"] = a.NapaCaPn; src["assembly.nissanPn"] = a.NissanPn;
                src["assembly.napaUsPn"] = a.NapaUsPn; src["assembly.sensenNumber"] = a.SensenNumber; src["assembly.jinboPn"] = a.JinboPn; src["assembly.topNutPn"] = a.TopNutPn; src["assembly.springPn"] = a.SpringPn;
                src["assembly.springSeatPn"] = a.SpringSeatPn; src["assembly.springRestPn"] = a.SpringRestPn; src["assembly.topMountPn"] = a.TopMountPn;
            }
        }
        var drawing = drawingId is { } d ? await db.Drawings.AsNoTracking().FirstOrDefaultAsync(x => x.Id == d) : null;
        if (drawing is not null)
        {
            src["drawing.number"] = drawing.DrawingNumber; src["drawing.title"] = drawing.Title;
            // The revision as engineering released it; read only, never changed here.
            src["drawing.rev"] = await db.DrawingRevisions.AsNoTracking().Where(r => r.DrawingId == drawing.Id && r.Status == RevisionStatus.Released)
                .OrderByDescending(r => r.Seq).Select(r => r.Revision).FirstOrDefaultAsync();
        }

        var values = new Dictionary<string, string?>(StringComparer.Ordinal);
        var repeatable = def.Sections.Where(s => s.Repeatable).Select(s => s.Key).ToHashSet();
        foreach (var f in def.Fields.Where(f => f.Section is null || !repeatable.Contains(f.Section)))
        {
            var key = f.Prefill is { Length: > 0 } k && src.ContainsKey(k) ? k
                : f.Prefill is null && part is not null ? f.Type switch { "part" => "part.number", "customer" => "part.customer", "product" => "part.productLine", _ => null } : null;
            if (key is not null && src.GetValueOrDefault(key) is { Length: > 0 } v && TextTypes.Contains(f.Type)) values[f.Key] = v;
        }
        return values;
    }

    /// <summary>Only fields that hold text are filled, so a number, date or pick list is never given a value it can't take.</summary>
    static readonly HashSet<string> TextTypes = ["text", "longtext", "part", "customer", "product", "supplier", "record", "equipment", "site", "department", "user"];
}
