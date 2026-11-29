using System.Security.Cryptography;
using System.Text;

namespace Torqd.Api.Projects;

public record TimeRow(Guid Id, Guid UserId, string UserName, Guid? WorkOrderId, Guid? ProjectId, DateTime StartedAt, DateTime? EndedAt, DateTime UpdatedAt, string Source);
public record CrewRow(Guid Id, Guid? WorkOrderId, Guid? ProjectId, DateTime StartedAt, DateTime EndedAt, int PausedMinutes, int CrewSize, string? Lead, string? Note);
public record PersonHours(Guid UserId, string UserName, int Entries, decimal Hours, DateTime First, DateTime Last);
public record PersonOrderHours(Guid UserId, string UserName, Guid? WorkOrderId, Guid? ProjectId, decimal Hours);

public class RollupResult
{
    public decimal CrewHours { get; init; }
    public decimal PeopleHours { get; init; }
    public decimal TotalHours { get; init; }
    public int Personnel { get; init; }
    public DateTime? DateFrom { get; init; }
    public DateTime? DateTo { get; init; }
    /// <summary>Clocks still running. They count once they stop (and the report is flagged then).</summary>
    public int Running { get; init; }
    public List<PersonHours> People { get; init; } = [];
    public List<PersonOrderHours> ByPersonAndOrder { get; init; } = [];
    public List<TimeRow> Counted { get; init; } = [];
    public List<CrewRow> Sessions { get; init; } = [];
    public string Fingerprint { get; init; } = "";
}

/// <summary>
/// Sequfloh's chargeback math (docs/chargeback-rules.md), kept free of the database so it can be tested on its own.
/// </summary>
public static class Rollup
{
    /// <summary>Crew labor hours for one session = worked time (start to stop, minus paused time) x crew size.</summary>
    public static decimal CrewHours(CrewRow s)
    {
        var worked = (decimal)(s.EndedAt - s.StartedAt).TotalMinutes - s.PausedMinutes;
        return worked <= 0 ? 0 : worked / 60m * Math.Max(0, s.CrewSize);
    }

    /// <summary>
    /// Totals for a set of time entries and crew sessions. With a period, entries are cut to the period and sessions count when they start in it.
    /// Running clocks aren't counted until they stop.
    /// </summary>
    public static RollupResult Compute(IEnumerable<TimeRow> time, IEnumerable<CrewRow> crew, DateTime? from = null, DateTime? to = null)
    {
        var all = time.ToList();
        var counted = new List<TimeRow>();
        foreach (var t in all.Where(t => t.EndedAt != null))
        {
            var s = from is { } f && t.StartedAt < f ? f : t.StartedAt;
            var e = to is { } tt && t.EndedAt!.Value > tt ? tt : t.EndedAt!.Value;
            if (e > s) counted.Add(t with { StartedAt = s, EndedAt = e });
        }
        var sessions = crew.Where(c => (from is null || c.StartedAt >= from) && (to is null || c.StartedAt < to)).OrderBy(c => c.StartedAt).ToList();

        decimal Hrs(TimeRow t) => (decimal)(t.EndedAt!.Value - t.StartedAt).TotalMinutes / 60m;
        var people = counted.GroupBy(t => t.UserId).Select(g => new PersonHours(g.Key, g.First().UserName, g.Count(), Math.Round(g.Sum(Hrs), 2), g.Min(t => t.StartedAt), g.Max(t => t.EndedAt!.Value)))
            .OrderByDescending(p => p.Hours).ThenBy(p => p.UserName).ToList();
        var byOrder = counted.GroupBy(t => (t.UserId, t.WorkOrderId, t.ProjectId))
            .Select(g => new PersonOrderHours(g.Key.UserId, g.First().UserName, g.Key.WorkOrderId, g.Key.ProjectId, Math.Round(g.Sum(Hrs), 2)))
            .OrderBy(p => p.UserName).ToList();

        var peopleHours = counted.Sum(Hrs);
        var crewHours = sessions.Sum(CrewHours);
        var starts = counted.Select(t => t.StartedAt).Concat(sessions.Select(s => s.StartedAt)).ToList();
        var ends = counted.Select(t => t.EndedAt!.Value).Concat(sessions.Select(s => s.EndedAt)).ToList();

        return new RollupResult
        {
            CrewHours = Math.Round(crewHours, 2),
            PeopleHours = Math.Round(peopleHours, 2),
            TotalHours = Math.Round(crewHours + peopleHours, 2),
            Personnel = people.Count,
            DateFrom = starts.Count > 0 ? starts.Min() : null,
            DateTo = ends.Count > 0 ? ends.Max() : null,
            Running = all.Count(t => t.EndedAt == null),
            People = people,
            ByPersonAndOrder = byOrder,
            Counted = counted.OrderBy(t => t.StartedAt).ToList(),
            Sessions = sessions,
            Fingerprint = Fingerprint(all, sessions, from, to),
        };
    }

    public record Money(decimal? Labor, decimal Parts, decimal Other, decimal? Total);

    /// <summary>
    /// Labor = total hours x rate, rounded to cents; blank if either is blank. Parts = quantity x unit cost (no unit cost adds nothing).
    /// Other = the other cost lines. Total = labor + parts + other, blank when there is no labor cost and no other cost.
    /// </summary>
    public static Money Costs(decimal totalHours, decimal? rate, IEnumerable<(decimal Quantity, decimal? UnitCost)> parts, IEnumerable<decimal> others)
    {
        decimal? labor = rate is { } r ? Math.Round(totalHours * r, 2, MidpointRounding.AwayFromZero) : null;
        var partsCost = Math.Round(parts.Where(p => p.UnitCost != null).Sum(p => p.Quantity * p.UnitCost!.Value), 2, MidpointRounding.AwayFromZero);
        var otherList = others.ToList();
        var other = Math.Round(otherList.Sum(), 2, MidpointRounding.AwayFromZero);
        decimal? total = labor is null && otherList.Count == 0 ? null : (labor ?? 0) + partsCost + other;
        return new Money(labor, partsCost, other, total);
    }

    private static string Fingerprint(List<TimeRow> time, List<CrewRow> crew, DateTime? from, DateTime? to)
    {
        var sb = new StringBuilder($"{from:O}|{to:O}\n");
        foreach (var t in time.OrderBy(t => t.Id)) sb.Append($"t|{t.Id}|{t.StartedAt.Ticks}|{t.EndedAt?.Ticks}|{t.UpdatedAt.Ticks}|{t.WorkOrderId}|{t.ProjectId}\n");
        foreach (var c in crew.OrderBy(c => c.Id)) sb.Append($"c|{c.Id}|{c.StartedAt.Ticks}|{c.EndedAt.Ticks}|{c.PausedMinutes}|{c.CrewSize}\n");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..32];
    }
}
