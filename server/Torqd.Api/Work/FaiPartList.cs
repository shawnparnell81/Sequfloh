using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;

namespace Torqd.Api.Work;

/// <summary>One data row of an On the Water report, after sample rows and blank part numbers are left out.</summary>
public sealed record WaterRow(string Item, string? ProductLine, DateOnly? Expected, string Status);

/// <summary>One part after the report's rows for that part number are collapsed.</summary>
public sealed record CollapsedPart(string PartNumber, string? ProductLine, DateOnly? EstimatedArrival, string Status);

public sealed record FaiImportResult(int Added, int Updated, int Skipped);

/// <summary>
/// The weekly NetSuite "New Items On The Water" workbook, and how it meets the FAI parts list.
/// Part numbers are compared exactly as written, with surrounding spaces removed and nothing else changed.
/// </summary>
public static class FaiPartList
{
    public const string SheetName = "NewItemsOntheWaterReportResult";
    public const string SampleContainer = "SampleContainer";
    public const string NotAReport = "This file isn't an On the Water report.";

    static readonly string[] Headers =
    [
        "Shipment Number", "Expected Delivery Date", "Status", "Product Line", "Item", "Qty Expected",
        "Receiving Location", "WMS Container Status", "Manifest Number", "Container Number", "ARRIVALATDMA", "Key Application", "VIO",
    ];

    /// <summary>Reads the report. Sample rows (container SampleContainer) are left out. A bad file returns an error and no rows.</summary>
    public static (List<WaterRow>? Rows, string? Error) Read(Stream stream)
    {
        try
        {
            using var wb = new XLWorkbook(stream);
            var ws = wb.Worksheets.FirstOrDefault(s => s.Name == SheetName);
            if (ws is null) return (null, NotAReport);
            var header = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var cell in ws.Row(1).CellsUsed())
            {
                var name = cell.GetString().Trim();
                if (name.Length > 0 && !header.ContainsKey(name)) header[name] = cell.Address.ColumnNumber;
            }
            if (Headers.Any(h => !header.ContainsKey(h))) return (null, NotAReport);

            var rows = new List<WaterRow>();
            var last = ws.LastRowUsed()?.RowNumber() ?? 1;
            for (var r = 2; r <= last; r++)
            {
                var row = ws.Row(r);
                var item = Text(row, header["Item"]);
                if (item.Length == 0) continue;
                if (Text(row, header["Container Number"]) == SampleContainer) continue;
                var status = Text(row, header["Status"]);
                if (!FaiPartStatus.FromReport.Contains(status)) continue;
                var line = Text(row, header["Product Line"]);
                rows.Add(new WaterRow(item, line.Length == 0 ? null : line, CellDate(row.Cell(header["Expected Delivery Date"])), status));
            }
            return (rows, null);
        }
        catch (Exception)
        {
            return (null, NotAReport);
        }
    }

    /// <summary>
    /// One row per part number. If any of the part's rows is not Received, the date is the earliest Expected Delivery Date
    /// among those not-received rows and the status comes from them: In Transit when any of them is In Transit, otherwise To Be Shipped.
    /// When every row is Received, the status is Received and the date is the latest Expected Delivery Date.
    /// Blank dates are ignored. When every date in the group is blank, the date stays blank.
    /// The product line is the one on the row that supplied that date (the first such row in the file). When that row has no
    /// product line, the first product line in the same group is kept. A blank stays blank.
    /// </summary>
    public static List<CollapsedPart> Collapse(IEnumerable<WaterRow> rows)
    {
        var result = new List<CollapsedPart>();
        foreach (var group in rows.GroupBy(r => r.Item, StringComparer.Ordinal))
        {
            if (group.Key.Length == 0) continue;
            var list = group.ToList();
            var open = list.Where(r => r.Status != FaiPartStatus.Received).ToList();
            var pool = open.Count > 0 ? open : list;
            var status = open.Count > 0
                ? (open.Any(r => r.Status == FaiPartStatus.InTransit) ? FaiPartStatus.InTransit : FaiPartStatus.ToBeShipped)
                : FaiPartStatus.Received;
            var date = PickDate(pool, earliest: open.Count > 0);
            result.Add(new CollapsedPart(group.Key, LineFor(pool, date), date, status));
        }
        return result;
    }

    /// <summary>
    /// Adds parts that are not already on the list. Updates status and estimated arrival on a part that is already there,
    /// has no work order, and is not Completed. A part that already has a work order is left alone. A part that already has
    /// a Completed row is not added again. FAI due date is never changed. Rows that are not in the report are not removed.
    /// </summary>
    public static async Task<FaiImportResult> ApplyAsync(TorqdDb db, IReadOnlyList<CollapsedPart> parts, CancellationToken ct = default)
    {
        var existing = await db.FaiParts.ToListAsync(ct);
        var added = 0;
        var updated = 0;
        var skipped = 0;
        var now = DateTime.UtcNow;
        foreach (var part in parts)
        {
            var matches = existing.Where(e => string.Equals(e.PartNumber.Trim(), part.PartNumber, StringComparison.Ordinal)).ToList();
            if (matches.Count == 0)
            {
                var row = new FaiPart
                {
                    PartNumber = part.PartNumber,
                    ProductLine = part.ProductLine,
                    EstimatedArrival = part.EstimatedArrival,
                    Status = part.Status,
                    CreatedAt = now,
                    UpdatedAt = now,
                };
                db.FaiParts.Add(row);
                existing.Add(row);
                added++;
                continue;
            }
            var editable = matches.Where(e => e.WorkOrderId is null && e.Status != FaiPartStatus.Completed).ToList();
            if (editable.Count == 0) { skipped++; continue; }
            foreach (var row in editable)
            {
                row.Status = part.Status;
                row.EstimatedArrival = part.EstimatedArrival;
                row.UpdatedAt = now;
            }
            updated++;
        }
        await db.SaveChangesAsync(ct);
        return new FaiImportResult(added, updated, skipped);
    }

    /// <summary>
    /// When an FAI work order is created, fill the work order on each matching parts-list row and set it to In Work.
    /// The match is the order's PartNumber text against the row's PartNumber, both with surrounding spaces removed,
    /// compared character for character. It does not use the linked part id. A blank part number matches nothing.
    /// Rows that already have a work order are left alone, and Completed rows are left Completed.
    /// </summary>
    public static async Task LinkNewOrderAsync(TorqdDb db, WorkOrder order, string kind)
    {
        if (kind != WoKind.Fai) return;
        var key = (order.PartNumber ?? "").Trim();
        if (key.Length == 0) return;
        var rows = await db.FaiParts.Where(p => p.WorkOrderId == null && p.Status != FaiPartStatus.Completed).ToListAsync();
        var now = DateTime.UtcNow;
        foreach (var row in rows)
        {
            if (!string.Equals(row.PartNumber.Trim(), key, StringComparison.Ordinal)) continue;
            row.WorkOrderId = order.Id;
            row.Status = FaiPartStatus.InWork;
            row.UpdatedAt = now;
        }
    }

    /// <summary>When an FAI work order is closed, the parts-list row linked to that order becomes Completed. It is kept.</summary>
    public static async Task CompleteForClosedOrderAsync(TorqdDb db, WorkOrder order)
    {
        if (order.Status != WoStatus.Closed) return;
        if (!await db.WorkOrderTypes.AsNoTracking().AnyAsync(t => t.Id == order.TypeId && t.Kind == WoKind.Fai)) return;
        var rows = await db.FaiParts.Where(p => p.WorkOrderId == order.Id && p.Status != FaiPartStatus.Completed).ToListAsync();
        var now = DateTime.UtcNow;
        foreach (var row in rows)
        {
            row.Status = FaiPartStatus.Completed;
            row.UpdatedAt = now;
        }
    }

    static string Text(IXLRow row, int column) => row.Cell(column).GetString().Trim();

    static DateOnly? CellDate(IXLCell cell)
    {
        if (cell.IsEmpty()) return null;
        if (cell.DataType == XLDataType.DateTime)
            return DateOnly.FromDateTime(cell.GetDateTime());
        if (cell.DataType == XLDataType.Number && IsDateFormat(cell))
        {
            try { return DateOnly.FromDateTime(DateTime.FromOADate(cell.GetDouble())); }
            catch (ArgumentException) { return null; }
        }
        return null;
    }

    /// <summary>Excel's built-in date formats are ids 14 through 22. A custom format that names a day or a year counts too.</summary>
    static bool IsDateFormat(IXLCell cell)
    {
        var id = cell.Style.NumberFormat.NumberFormatId;
        if (id is >= 14 and <= 22) return true;
        var fmt = cell.Style.NumberFormat.Format ?? "";
        return fmt.Contains('y') || fmt.Contains('Y') || fmt.Contains('d') || fmt.Contains('D');
    }

    static DateOnly? PickDate(List<WaterRow> pool, bool earliest)
    {
        DateOnly? best = null;
        foreach (var row in pool)
        {
            if (row.Expected is not { } day) continue;
            if (best is null || (earliest ? day < best : day > best)) best = day;
        }
        return best;
    }

    static string? LineFor(List<WaterRow> pool, DateOnly? date)
    {
        var dated = date is null ? pool : pool.Where(r => r.Expected == date).ToList();
        foreach (var row in dated)
            if (!string.IsNullOrEmpty(row.ProductLine)) return row.ProductLine;
        foreach (var row in pool)
            if (!string.IsNullOrEmpty(row.ProductLine)) return row.ProductLine;
        return null;
    }
}
