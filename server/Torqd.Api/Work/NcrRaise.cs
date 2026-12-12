using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;

namespace Torqd.Api.Work;

/// <summary>Opens an NCR from a record that already exists, copying only what that record holds.</summary>
public static class NcrRaise
{
    public const string Inspection = "inspection";
    public const string Fai = "fai";
    public const string WorkOrder = "work-order";
    public const string Complaint = "complaint";
    public const string Scar = "scar";
    public const string Supplier = "supplier";

    public sealed record Draft(
        Guid? PartId, string? PartNumber, string? PartDescription, Guid? DrawingId,
        int? QuantityAffected, string? Found, string? FoundByName, DateOnly? FoundOn,
        Guid? SourceWorkOrderId, Guid? InspectionRequestId);

    public sealed record SourceLink(string Type, Guid Id, string Label, string Href);

    public static DateOnly Today() => LocalDay(DateTime.UtcNow);

    public static DateOnly LocalDay(DateTime utc)
    {
        var zone = Zone();
        var value = utc.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(utc, DateTimeKind.Utc) : utc.ToUniversalTime();
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(value, zone));
    }

    static TimeZoneInfo Zone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("America/New_York"); }
        catch { return TimeZoneInfo.Utc; }
    }

    /// <summary>The work order's drawing when it has one, otherwise the drawing already linked to the part. Nothing is created.</summary>
    public static async Task<Guid?> DrawingAsync(TorqdDb db, Guid? workOrderId, Guid? partId)
    {
        if (workOrderId is Guid wid)
        {
            var onOrder = await db.WorkOrders.AsNoTracking().Where(w => w.Id == wid).Select(w => w.DrawingId).FirstOrDefaultAsync();
            if (onOrder is not null) return onOrder;
        }
        if (partId is not Guid pid) return null;
        return await (from l in db.PartDrawingLinks.AsNoTracking()
                      where l.PartId == pid
                      join d in db.Drawings.AsNoTracking() on l.DrawingId equals d.Id
                      orderby d.NumberKey
                      select (Guid?)d.Id).FirstOrDefaultAsync();
    }

    /// <summary>Keeps a part number and description the source already stored. Fills a missing description from the part, and leaves both blank when there is no part.</summary>
    public static async Task<(Guid? PartId, string? Number, string? Description)> PartAsync(TorqdDb db, Guid? partId, string? number, string? description)
    {
        if (partId is not Guid pid)
            return (null, string.IsNullOrWhiteSpace(number) ? null : number.Trim(), string.IsNullOrWhiteSpace(description) ? null : description.Trim());
        var part = await db.Parts.AsNoTracking().Where(p => p.Id == pid).Select(p => new { p.PartNumber, p.Description }).FirstOrDefaultAsync();
        if (part is null) return (null, null, null);
        var n = string.IsNullOrWhiteSpace(number) ? part.PartNumber : number.Trim();
        var d = string.IsNullOrWhiteSpace(description) ? part.Description : description.Trim();
        return (pid, n, d);
    }

    public static string Who(string? discoveredBy, string current) =>
        string.IsNullOrWhiteSpace(discoveredBy) ? current : discoveredBy.Trim();

    public static string? JoinFound(IEnumerable<string?> parts)
    {
        var lines = parts.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()).ToList();
        if (lines.Count == 0) return null;
        var text = string.Join("\n", lines);
        return text.Length <= 4000 ? text : text[..4000];
    }

    public static bool FailedLine(string? result)
    {
        if (string.IsNullOrWhiteSpace(result)) return false;
        return result.Contains("fail", StringComparison.OrdinalIgnoreCase)
            || result.Contains("reject", StringComparison.OrdinalIgnoreCase);
    }

    public static string? InspectionFound(InspectionRequest r, IReadOnlyList<InspectionReportLine> lines)
    {
        var bits = new List<string?>();
        if (!string.IsNullOrWhiteSpace(r.Reason)) bits.Add(r.Reason);
        foreach (var line in lines.OrderBy(l => l.Seq))
        {
            if (!FailedLine(line.Result)) continue;
            var text = string.Join(", ", new[]
            {
                string.IsNullOrWhiteSpace(line.Parameter) ? null : line.Parameter.Trim(),
                string.IsNullOrWhiteSpace(line.Specification) ? null : "spec " + line.Specification.Trim(),
                string.IsNullOrWhiteSpace(line.Actual) ? null : "actual " + line.Actual.Trim(),
                string.IsNullOrWhiteSpace(line.Result) ? null : line.Result.Trim(),
            }.Where(s => s is not null));
            if (text.Length > 0) bits.Add(text);
        }
        if (InspectionEndpoints.IsAql(r.InspectionType))
        {
            var counts = new List<string>();
            if (r.DefectsFound is int found) counts.Add($"found {found}");
            if (r.CriticalDefects is int critical) counts.Add($"critical {critical}");
            if (r.MajorDefects is int major) counts.Add($"major {major}");
            if (r.MinorDefects is int minor) counts.Add($"minor {minor}");
            if (counts.Count > 0) bits.Add("AQL defects: " + string.Join(", ", counts));
        }
        return JoinFound(bits);
    }

    /// <summary>Creates the NCR. When <paramref name="once"/> is set, a second raise for the same source is refused.</summary>
    public static async Task<IResult> Open(TorqdDb db, CurrentUser current, AuditTrail audit, string sourceType, Guid sourceId, Draft draft, string already, Func<NcrRecord, Task>? after = null, bool once = true)
    {
        var me = (await current.GetAsync())!;
        if (once && await Exists(db, sourceType, sourceId)) return Validate.Problem(already, 409);
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("LOCK TABLE ncr_records IN SHARE ROW EXCLUSIVE MODE");
        if (once && await Exists(db, sourceType, sourceId)) return Validate.Problem(already, 409);
        var ncr = new NcrRecord
        {
            Number = await NcrEndpoints.NextNumberAsync(db),
            CreatedById = me.Id, CreatedByName = me.DisplayName, UpdatedByName = me.DisplayName,
            PartId = draft.PartId, PartNumber = draft.PartNumber, PartDescription = draft.PartDescription,
            DrawingId = draft.DrawingId, QuantityAffected = draft.QuantityAffected,
            Found = draft.Found, FoundByName = draft.FoundByName, FoundOn = draft.FoundOn,
            SourceWorkOrderId = draft.SourceWorkOrderId, SourceType = sourceType, SourceId = sourceId,
            InspectionRequestId = draft.InspectionRequestId,
        };
        ncr.NumberKey = ncr.Number.ToUpperInvariant();
        db.NcrRecords.Add(ncr);
        if (after is not null) await after(ncr);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        await audit.RecordAsync("create", "ncr", ncr.Id.ToString(), $"Opened {ncr.Number} from {sourceType}");
        return Results.Ok(new { id = ncr.Id, number = ncr.Number });
    }

    static Task<bool> Exists(TorqdDb db, string sourceType, Guid sourceId) =>
        db.NcrRecords.AnyAsync(n => n.SourceType == sourceType && n.SourceId == sourceId);

    public static async Task<SourceLink?> SourceAsync(TorqdDb db, NcrRecord x)
    {
        if (x.SourceType is null || x.SourceId is not Guid id) return null;
        return x.SourceType switch
        {
            Inspection => await db.InspectionRequests.AsNoTracking().Where(i => i.Id == id).Select(i => new SourceLink(Inspection, i.Id, i.Number, "/inspections/" + i.Id)).FirstOrDefaultAsync(),
            Fai or WorkOrder => await db.WorkOrders.AsNoTracking().Where(w => w.Id == id).Select(w => new SourceLink(x.SourceType, w.Id, w.Number, "/work-orders/" + w.Id)).FirstOrDefaultAsync(),
            Complaint => await db.Complaints.AsNoTracking().Where(c => c.Id == id).Select(c => new SourceLink(Complaint, c.Id, c.Number, "/m/complaints/" + c.Id)).FirstOrDefaultAsync(),
            Scar => await db.Scars.AsNoTracking().Where(s => s.Id == id).Select(s => new SourceLink(Scar, s.Id, s.Number, "/m/scars/" + s.Id)).FirstOrDefaultAsync(),
            Supplier => await db.Suppliers.AsNoTracking().Where(s => s.Id == id).Select(s => new SourceLink(Supplier, s.Id, s.Code + " " + s.Name, "/m/suppliers/" + s.Id)).FirstOrDefaultAsync(),
            _ => null,
        };
    }
}
