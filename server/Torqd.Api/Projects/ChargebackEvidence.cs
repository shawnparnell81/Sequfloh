using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Work;

namespace Torqd.Api.Projects;

public record OrderFound(string? DateDiscovered, string? DiscoveredBy, string? PurchaseOrder, int? QtyAffected, string? WarrantyClaim, string? RecallNumber, string? RepairMethod)
{
    public bool Any => DateDiscovered is not null || DiscoveredBy is not null || PurchaseOrder is not null || QtyAffected is not null || WarrantyClaim is not null || RecallNumber is not null || RepairMethod is not null;
}
public record CbTestFile(Guid FileId, Guid WorkOrderId, string On, string Name, string? Batch, string? TestDate, int? Tested, int? Passed, int? Failed, List<TestKeyValue> KeyValues);
public record CbFile(Guid FileId, Guid WorkOrderId, string On, string Name, DateTime At, string? By);
public record CbTimeEvent(DateTime At, string Who, string On, string Event);
public record CbEvidence(List<CbTestFile> Tests, List<CbFile> Attachments, List<CbFile> Photos, List<CbFile> EightD, List<CbTimeEvent> TimeEvents);

/// <summary>What the chargeback shows from the linked work orders beyond hours: test results, photos, attachments, 8D files and the start, pause, resume and stop log.</summary>
public static partial class ChargebackEvidence
{
    [GeneratedRegex("8d", RegexOptions.IgnoreCase)] private static partial Regex EightDName();
    public static bool IsPhoto(string name) => Path.GetExtension(name).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png";
    public static bool IsEightD(string name) => EightDName().IsMatch(name);

    /// <summary>
    /// The clock events of a set of time entries: clocked on, paused for break or lunch, clocked back on, clocked off. A pause is an entry of its own
    /// (source "pause") that starts when the job entry stops and ends when the next job entry starts, so those moments read as Pause and Resume, not Stop and Start.
    /// </summary>
    public static List<CbTimeEvent> TimeEvents(IReadOnlyList<TimeEntry> entries, Func<Guid?, string> on)
    {
        var jobs = entries.Where(e => e.Source != "pause" && e.WorkOrderId != null).ToList();
        var pauses = entries.Where(e => e.Source == "pause").ToList();
        var tol = TimeSpan.FromSeconds(30);
        var ev = new List<CbTimeEvent>();
        foreach (var j in jobs)
        {
            var added = j.Source == "manual" ? " (added after the fact)" : "";
            var resumed = pauses.Any(p => p.UserId == j.UserId && p.EndedAt is { } pe && (j.StartedAt - pe).Duration() <= tol);
            ev.Add(new(j.StartedAt, j.UserName, on(j.WorkOrderId), (resumed ? "Clocked back on job" : "Clocked on job") + added));
            if (j.EndedAt is { } end)
            {
                var paused = pauses.FirstOrDefault(p => p.UserId == j.UserId && (p.StartedAt - end).Duration() <= tol);
                ev.Add(paused is null ? new(end, j.UserName, on(j.WorkOrderId), "Clocked off job" + added)
                    : new(paused.StartedAt, j.UserName, on(j.WorkOrderId), $"Paused for {(paused.Activity ?? "break").ToLowerInvariant()}"));
            }
        }
        // a pause that ended with no job clock started after it (the order was closed or put on hold meanwhile)
        foreach (var p in pauses.Where(p => p.EndedAt is not null && !jobs.Any(j => j.UserId == p.UserId && (j.StartedAt - p.EndedAt!.Value).Duration() <= tol)))
            ev.Add(new(p.EndedAt!.Value, p.UserName, on(p.ResumeWorkOrderId), "Pause ended"));
        return [.. ev.OrderBy(e => e.At).ThenBy(e => e.Who)];
    }

    public static async Task<CbEvidence> LoadAsync(TorqdDb db, ChargebackReport r, List<Guid> ids, Dictionary<Guid, string> numbers, ChargebackEndpoints.Gathered live)
    {
        string On(Guid? w) => w is { } x && numbers.TryGetValue(x, out var n) ? n : "Project";
        var orders = await db.WorkOrders.AsNoTracking().Where(w => ids.Contains(w.Id)).Select(w => new { w.Id, w.Number, w.Include8D }).ToListAsync();
        foreach (var o in orders) numbers[o.Id] = o.Number;
        var files = await db.Files.AsNoTracking().Where(f => f.WorkOrderId != null && ids.Contains(f.WorkOrderId.Value) && f.Scope == FileScope.WorkOrder && f.ArchivedAt == null).OrderBy(f => f.NameKey).ToListAsync();
        var fileIds = files.Select(f => f.Id).ToList();
        var filled = (await db.FilledForms.AsNoTracking().Where(f => fileIds.Contains(f.FileId)).Select(f => f.FileId).ToListAsync()).ToHashSet();
        var testRows = await db.WorkOrderTestFiles.AsNoTracking().Where(t => ids.Contains(t.WorkOrderId)).OrderBy(t => t.TestDate).ThenBy(t => t.Batch).ThenBy(t => t.CreatedAt).ToListAsync();
        var testFileIds = testRows.Select(t => t.FileId).ToHashSet();
        var eight = orders.Where(o => o.Include8D).Select(o => o.Id).ToHashSet();
        var tests = testRows.Where(t => files.Any(f => f.Id == t.FileId)).Select(t => new CbTestFile(t.FileId, t.WorkOrderId, On(t.WorkOrderId), t.FileName, t.Batch, t.TestDate?.ToString("yyyy-MM-dd"), t.Tested, t.Passed, t.Failed,
            JsonSerializer.Deserialize<List<TestKeyValue>>(t.KeyValues, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [])).ToList();
        CbFile F(StoredFile f) => new(f.Id, f.WorkOrderId!.Value, On(f.WorkOrderId), f.Name, f.CreatedAt, f.CreatedByName);
        var rest = files.Where(f => !filled.Contains(f.Id) && !testFileIds.Contains(f.Id)).ToList();
        var eightD = rest.Where(f => eight.Contains(f.WorkOrderId!.Value) && IsEightD(f.Name)).ToList();
        var other = rest.Except(eightD).ToList();

        // clock events: the linked orders' time, cut to the period for a period report
        var q = db.TimeEntries.AsNoTracking().Where(t => (t.WorkOrderId != null && ids.Contains(t.WorkOrderId.Value)) || (t.Source == "pause" && t.ResumeWorkOrderId != null && ids.Contains(t.ResumeWorkOrderId.Value)));
        if (r.Scope == ChargebackScope.Period && r.PeriodStart is { } ps && r.PeriodEnd is { } pe) q = q.Where(t => t.StartedAt < pe && (t.EndedAt ?? DateTime.MaxValue) > ps);
        var entries = await q.ToListAsync();
        var events = TimeEvents(entries, On);
        foreach (var s in live.Rollup.Sessions.Where(s => s.WorkOrderId is { } w && ids.Contains(w)))
        {
            events.Add(new(s.StartedAt, s.Lead is { Length: > 0 } l ? $"Crew of {s.CrewSize} (lead {l})" : $"Crew of {s.CrewSize}", On(s.WorkOrderId), "Crew time started"));
            events.Add(new(s.EndedAt, s.Lead is { Length: > 0 } l2 ? $"Crew of {s.CrewSize} (lead {l2})" : $"Crew of {s.CrewSize}", On(s.WorkOrderId), s.PausedMinutes > 0 ? $"Crew time stopped (paused {s.PausedMinutes} min, not counted)" : "Crew time stopped"));
        }
        return new CbEvidence(tests, [.. other.Where(f => !IsPhoto(f.Name)).Select(F)], [.. other.Where(f => IsPhoto(f.Name)).Select(F)], [.. eightD.Select(F)], [.. events.OrderBy(e => e.At)]);
    }
}
