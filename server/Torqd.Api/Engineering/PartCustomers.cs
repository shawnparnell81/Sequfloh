using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;

namespace Torqd.Api.Engineering;

/// <summary>
/// The customers a part is for. The part's Customer text is kept as the names joined (by list order), so search, the export and new work orders
/// keep showing the part's customer as before.
/// </summary>
public static class PartCustomerNames
{
    public const int Max = 200;

    public static string? Join(IEnumerable<string> names)
    {
        var list = names.ToList();
        if (list.Count == 0) return null;
        var all = string.Join(", ", list);
        if (all.Length <= Max) return all;
        for (var n = list.Count - 1; n >= 1; n--)
        {
            var s = $"{string.Join(", ", list.Take(n))} +{list.Count - n} more";
            if (s.Length <= Max) return s;
        }
        return list[0].Length <= Max ? list[0] : list[0][..Max];
    }

    /// <summary>Rewrites the Customer text of these parts from their customers. Call after the links are saved.</summary>
    public static async Task RefreshAsync(TorqdDb db, ICollection<Guid> partIds, CancellationToken ct = default)
    {
        if (partIds.Count == 0) return;
        var names = (await (from k in db.PartCustomers.AsNoTracking().Where(k => partIds.Contains(k.PartId))
                            join c in db.Customers.AsNoTracking() on k.CustomerId equals c.Id
                            select new { k.PartId, c.Name, c.SortOrder, c.NameKey }).ToListAsync(ct))
            .GroupBy(x => x.PartId).ToDictionary(g => g.Key, g => Join(g.OrderBy(x => x.SortOrder).ThenBy(x => x.NameKey).Select(x => x.Name)));
        foreach (var chunk in partIds.Chunk(500))
        {
            var parts = await db.Parts.Where(p => chunk.Contains(p.Id)).ToListAsync(ct);
            foreach (var p in parts) p.Customer = names.GetValueOrDefault(p.Id);
        }
        await db.SaveChangesAsync(ct);
    }
}
