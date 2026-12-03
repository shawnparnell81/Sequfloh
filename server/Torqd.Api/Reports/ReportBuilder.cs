using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Projects;

namespace Torqd.Api.Reports;

public record Kv(string Label, object? Value, string Format);
public record CountRow(string Label, int Count);
public record GroupRow(string Label, int Orders, int Opened, int Closed, int Cancelled, decimal People, decimal Crew, decimal Total);
public record HoursRow(string Label, string? Sub, int Entries, decimal People, decimal Crew, decimal Total);
public record PersonRow(string Person, int Entries, decimal Hours, DateTime First, DateTime Last);
public record OrderRow(Guid Id, string Number, string Title, string Type, string? Line, string? Project, string Status, string? Part, DateTime CreatedAt, DateTime? ClosedAt, string? ClosedBy,
    DateTime? CancelledAt, bool OpenedIn, bool ClosedIn, bool CancelledIn, decimal People, decimal Crew, decimal Total);
public record EntryRow(string Person, string On, DateTime Start, DateTime End, decimal Hours, string Source);
public record CrewOut(string On, DateTime Start, DateTime End, int Paused, int CrewSize, string? Lead, decimal Hours);
public record ProjectOut(Guid Id, string Name, string Status, int Orders, decimal People, decimal Crew, decimal Total, bool OpenedIn, bool ClosedIn);
public record CbOut(Guid Id, int Seq, string Title, string? Supplier, decimal TotalHours, decimal? Total);
public record FormOut(Guid Id, string Form, string? Reference, string Status, DateTime? SubmittedAt, DateTime? SignedOffAt);

public class ReportData
{
    public DateTime AsOf { get; init; } = DateTime.UtcNow;
    public List<Kv> Summary { get; init; } = [];
    public List<CountRow> ByStatus { get; init; } = [];
    public List<GroupRow> ByType { get; init; } = [];
    public List<GroupRow> ByLine { get; init; } = [];
    public List<PersonRow> People { get; init; } = [];
    public List<HoursRow> Days { get; init; } = [];
    public List<HoursRow> OrderHours { get; init; } = [];
    public List<OrderRow> Orders { get; init; } = [];
    public List<OrderRow> TopOrders { get; init; } = [];
    public List<CrewOut> Crew { get; init; } = [];
    public List<EntryRow> Entries { get; init; } = [];
    public List<ProjectOut> Projects { get; init; } = [];
    public List<CbOut> Chargebacks { get; init; } = [];
    public List<FormOut> Forms { get; init; } = [];
    public int Running { get; init; }
}

public static class ReportSections
{
    public record Def(string Key, string Label, bool On);
    public static readonly Dictionary<string, Def[]> ByKind = new()
    {
        [ReportKind.Monthly] =
        [
            new("summary", "Month at a glance", true), new("bytype", "By work order type", true), new("byline", "By product line", true), new("projects", "Projects", true),
            new("people", "Hours by person", true), new("toporders", "Most hours by work order", true), new("chargebacks", "Chargebacks made", true), new("forms", "Forms submitted and signed off", true), new("notes", "Notes", true),
        ],
        [ReportKind.Time] =
        [
            new("summary", "Totals", true), new("people", "Hours by person", true), new("days", "Hours by day", true), new("orders", "Hours by work order or project", true),
            new("crew", "Crew and day-worker sessions", true), new("entries", "Every time entry", false), new("notes", "Notes", true),
        ],
        [ReportKind.WorkOrders] =
        [
            new("summary", "Totals", true), new("bystatus", "By status now", true), new("bytype", "By work order type", true), new("byline", "By product line", true),
            new("orders", "Work orders", true), new("notes", "Notes", true),
        ],
    };
    public static IEnumerable<string> Defaults(string kind) => ByKind[kind].Where(d => d.On).Select(d => d.Key);
    public static bool Valid(string kind, string key) => ByKind[kind].Any(d => d.Key == key);
}

/// <summary>Works a saved report's figures out from the records as they are now.</summary>
public static class ReportBuilder
{
    record Meta(Guid Id, string Number, string Title, Guid TypeId, string TypeName, Guid? LineId, string? LineName, Guid? ProjectId, string? ProjectName, string Status, string? Part,
        DateTime CreatedAt, DateTime? ClosedAt, string? ClosedByName, DateTime? CancelledAt);

    public static TimeZoneInfo Zone(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { return TimeZoneInfo.Utc; }
    }

    static bool In(DateTime? t, DateTime pFrom, DateTime to) => t is { } x && x >= pFrom && x < to;

    public static async Task<ReportData> BuildAsync(TorqdDb db, SavedReport r, HashSet<Guid>? visibleUserIds = null)
    {
        var pFrom = DateTime.SpecifyKind(r.PeriodStart, DateTimeKind.Utc);
        var to = DateTime.SpecifyKind(r.PeriodEnd, DateTimeKind.Utc);
        var zone = Zone(r.TimeZone);

        var timeQ = db.TimeEntries.AsNoTracking().Where(t => t.Source != "pause" && t.StartedAt < to && (t.EndedAt == null || t.EndedAt > pFrom));
        if (visibleUserIds is not null) timeQ = timeQ.Where(t => visibleUserIds.Contains(t.UserId));
        var timeAll = await timeQ
            .Select(t => new TimeRow(t.Id, t.UserId, t.UserName, t.WorkOrderId, t.ProjectId, t.StartedAt, t.EndedAt, t.UpdatedAt, t.Source)).ToListAsync();
        var crewAll = await db.CrewSessions.AsNoTracking().Where(c => c.StartedAt >= pFrom && c.StartedAt < to)
            .Select(c => new CrewRow(c.Id, c.WorkOrderId, c.ProjectId, c.StartedAt, c.EndedAt, c.PausedMinutes, c.CrewSize, c.Lead, c.Note)).ToListAsync();
        var activities = await db.TimeEntries.AsNoTracking().Where(t => t.StartedAt < to && (t.EndedAt == null || t.EndedAt > pFrom) && t.WorkOrderId == null && t.ProjectId == null)
            .Select(t => new { t.Id, t.Activity }).ToDictionaryAsync(x => x.Id, x => x.Activity);

        var woIds = timeAll.Where(t => t.WorkOrderId != null).Select(t => t.WorkOrderId!.Value).Concat(crewAll.Where(c => c.WorkOrderId != null).Select(c => c.WorkOrderId!.Value)).Distinct().ToList();
        var metas = await (from w in db.WorkOrders.AsNoTracking()
                           where woIds.Contains(w.Id) || (w.CreatedAt >= pFrom && w.CreatedAt < to) || (w.ClosedAt >= pFrom && w.ClosedAt < to) || (w.CancelledAt >= pFrom && w.CancelledAt < to)
                           join t in db.WorkOrderTypes on w.TypeId equals t.Id
                           select new Meta(w.Id, w.Number, w.Title, w.TypeId, t.Name, w.ProductLineId, db.ProductLines.Where(l => l.Id == w.ProductLineId).Select(l => l.Name).FirstOrDefault(),
                               w.ProjectId, db.Projects.Where(p => p.Id == w.ProjectId).Select(p => p.Name).FirstOrDefault(), w.Status, w.PartNumber, w.CreatedAt, w.ClosedAt, w.ClosedByName, w.CancelledAt)).ToListAsync();
        var meta = metas.ToDictionary(m => m.Id);
        var projectNames = await db.Projects.AsNoTracking().Select(p => new { p.Id, p.Name, p.Status, p.CreatedAt, p.ClosedAt }).ToListAsync();

        // Filters (monthly reports cover the whole shop).
        bool WoOk(Meta m) => (r.FilterTypeId is null || m.TypeId == r.FilterTypeId) && (r.FilterLineId is null || m.LineId == r.FilterLineId)
            && (r.FilterProjectId is null || m.ProjectId == r.FilterProjectId) && (r.FilterStatus is null || m.Status == r.FilterStatus);
        bool OnOk(Guid? woId, Guid? projectId)
        {
            if (woId is { } w) return meta.TryGetValue(w, out var m) && WoOk(m);
            if (r.FilterTypeId is not null || r.FilterLineId is not null || r.FilterStatus is not null) return false;
            return r.FilterProjectId is null || projectId == r.FilterProjectId;
        }
        var time = timeAll.Where(t => OnOk(t.WorkOrderId, t.ProjectId) && (r.FilterUserId is null || t.UserId == r.FilterUserId)).ToList();
        // Crew sessions aren't tied to one person, so a person filter leaves them out.
        var crew = r.FilterUserId is null ? crewAll.Where(c => OnOk(c.WorkOrderId, c.ProjectId)).ToList() : [];
        var roll = Rollup.Compute(time, crew, pFrom, to);

        string OnLabel(Guid? wo, Guid? project, Guid entryId) =>
            wo is { } w && meta.TryGetValue(w, out var m) ? $"{m.Number} {m.Title}" :
            project is { } p ? $"Project: {projectNames.FirstOrDefault(x => x.Id == p)?.Name ?? "?"}" :
            activities.TryGetValue(entryId, out var a) && !string.IsNullOrWhiteSpace(a) ? $"General: {a}" : "General work";
        decimal H(TimeRow t) => (decimal)(t.EndedAt!.Value - t.StartedAt).TotalMinutes / 60m;

        var peopleByWo = roll.Counted.Where(t => t.WorkOrderId != null).GroupBy(t => t.WorkOrderId!.Value).ToDictionary(g => g.Key, g => g.Sum(H));
        var crewByWo = roll.Sessions.Where(c => c.WorkOrderId != null).GroupBy(c => c.WorkOrderId!.Value).ToDictionary(g => g.Key, g => g.Sum(Rollup.CrewHours));

        // Orders: opened, closed or cancelled in the period, or worked in it.
        var orders = metas.Where(m => WoOk(m) && (In(m.CreatedAt, pFrom, to) || In(m.ClosedAt, pFrom, to) || In(m.CancelledAt, pFrom, to) || peopleByWo.ContainsKey(m.Id) || crewByWo.ContainsKey(m.Id)))
            .Select(m =>
            {
                var p = Math.Round(peopleByWo.GetValueOrDefault(m.Id), 2); var c = Math.Round(crewByWo.GetValueOrDefault(m.Id), 2);
                return new OrderRow(m.Id, m.Number, m.Title, m.TypeName, m.LineName, m.ProjectName, m.Status, m.Part, m.CreatedAt, m.ClosedAt, m.ClosedByName, m.CancelledAt,
                    In(m.CreatedAt, pFrom, to), In(m.ClosedAt, pFrom, to), In(m.CancelledAt, pFrom, to), p, c, p + c);
            }).OrderBy(o => o.Number).ToList();

        List<GroupRow> Group(Func<OrderRow, string> key) => orders.GroupBy(key).Select(g => new GroupRow(g.Key, g.Count(), g.Count(o => o.OpenedIn), g.Count(o => o.ClosedIn), g.Count(o => o.CancelledIn),
            g.Sum(o => o.People), g.Sum(o => o.Crew), g.Sum(o => o.Total))).OrderByDescending(x => x.Orders).ThenBy(x => x.Label).ToList();

        var closedIn = orders.Where(o => o.ClosedIn && o.ClosedAt is not null).ToList();
        decimal? avgDays = closedIn.Count == 0 ? null : Math.Round((decimal)closedIn.Average(o => (o.ClosedAt!.Value - o.CreatedAt).TotalDays), 1);

        var people = roll.People.Select(p => new PersonRow(p.UserName, p.Entries, p.Hours, p.First, p.Last)).ToList();
        var days = Days(roll.Counted, roll.Sessions, zone, pFrom, to);
        var orderHours = roll.Counted.GroupBy(t => (t.WorkOrderId, t.WorkOrderId is null ? t.ProjectId : null, t.WorkOrderId is null && t.ProjectId is null ? (activities.GetValueOrDefault(t.Id) ?? "") : ""))
            .Select(g => (Label: OnLabel(g.Key.Item1, g.Key.Item2, g.First().Id), Sub: g.Key.Item1 is { } w && meta.TryGetValue(w, out var m) ? m.TypeName : null, Entries: g.Count(), People: g.Sum(H), Crew: 0m, Wo: g.Key.Item1, Pr: g.Key.Item2))
            .ToList();
        foreach (var grp in roll.Sessions.GroupBy(c => (c.WorkOrderId, c.WorkOrderId is null ? c.ProjectId : null)))
        {
            var i = orderHours.FindIndex(x => x.Wo == grp.Key.Item1 && x.Pr == grp.Key.Item2 && (x.Wo != null || x.Pr != null));
            var hrs = grp.Sum(Rollup.CrewHours);
            if (i >= 0) orderHours[i] = orderHours[i] with { Crew = hrs };
            else orderHours.Add((OnLabel(grp.Key.Item1, grp.Key.Item2, Guid.Empty), grp.Key.Item1 is { } w && meta.TryGetValue(w, out var m) ? m.TypeName : null, 0, 0m, hrs, grp.Key.Item1, grp.Key.Item2));
        }

        var data = new ReportData
        {
            Running = roll.Running,
            Days = days,
            People = people,
            OrderHours = orderHours.Select(x => new HoursRow(x.Label, x.Sub, x.Entries, Math.Round(x.People, 2), Math.Round(x.Crew, 2), Math.Round(x.People + x.Crew, 2))).OrderByDescending(x => x.Total).ThenBy(x => x.Label).ToList(),
            Crew = roll.Sessions.Select(c => new CrewOut(OnLabel(c.WorkOrderId, c.ProjectId, Guid.Empty), c.StartedAt, c.EndedAt, c.PausedMinutes, c.CrewSize, c.Lead, Math.Round(Rollup.CrewHours(c), 2))).ToList(),
            Entries = roll.Counted.Select(t => new EntryRow(t.UserName, OnLabel(t.WorkOrderId, t.ProjectId, t.Id), t.StartedAt, t.EndedAt!.Value, Math.Round(H(t), 2), t.Source)).ToList(),
            Orders = orders,
            TopOrders = orders.Where(o => o.Total > 0).OrderByDescending(o => o.Total).ThenBy(o => o.Number).Take(10).ToList(),
            ByStatus = orders.GroupBy(o => o.Status).Select(g => new CountRow(g.Key, g.Count())).OrderByDescending(x => x.Count).ToList(),
            ByType = Group(o => o.Type),
            ByLine = Group(o => o.Line ?? "No product line"),
        };

        var hoursKv = new List<Kv>
        {
            new("Registered people hours", roll.PeopleHours, "hours"), new("Crew and day-worker hours", roll.CrewHours, "hours"), new("Total hours", roll.TotalHours, "hours"),
            new("Personnel", roll.Personnel, "count"),
        };
        if (r.Kind == ReportKind.Time)
        {
            data.Summary.AddRange(hoursKv);
            data.Summary.AddRange([new("Time entries", roll.Counted.Count, "count"), new("Crew sessions", roll.Sessions.Count, "count"), new("Work orders worked", peopleByWo.Keys.Union(crewByWo.Keys).Count(), "count"),
                new("First time", roll.DateFrom, "date"), new("Last time", roll.DateTo, "date")]);
        }
        else if (r.Kind == ReportKind.WorkOrders)
        {
            data.Summary.AddRange([new("Work orders", orders.Count, "count"), new("Opened in the period", orders.Count(o => o.OpenedIn), "count"), new("Closed in the period", closedIn.Count, "count"),
                new("Cancelled in the period", orders.Count(o => o.CancelledIn), "count"), new("Still open now", orders.Count(o => WoStatus.Open.Contains(o.Status)), "count"),
                new("Average days to close", avgDays, "days"), new("Hours in the period", orders.Sum(o => o.Total), "hours")]);
        }
        else
        {
            // Projects active in the month: hours on the project or its orders, or opened or closed in it.
            var projHours = new Dictionary<Guid, (decimal p, decimal c, HashSet<Guid> wos)>();
            void AddP(Guid? pid, Guid? wo, decimal p, decimal c)
            {
                var id = pid ?? (wo is { } w && meta.TryGetValue(w, out var m) ? m.ProjectId : null);
                if (id is not { } k) return;
                var cur = projHours.GetValueOrDefault(k, (0m, 0m, new HashSet<Guid>()));
                if (wo is { } ww) cur.Item3.Add(ww);
                projHours[k] = (cur.Item1 + p, cur.Item2 + c, cur.Item3);
            }
            foreach (var t in roll.Counted) AddP(t.WorkOrderId is null ? t.ProjectId : null, t.WorkOrderId, H(t), 0);
            foreach (var c in roll.Sessions) AddP(c.WorkOrderId is null ? c.ProjectId : null, c.WorkOrderId, 0, Rollup.CrewHours(c));
            data.Projects.AddRange(projectNames.Where(p => projHours.ContainsKey(p.Id) || In(p.CreatedAt, pFrom, to) || In(p.ClosedAt, pFrom, to)).Select(p =>
            {
                var h = projHours.GetValueOrDefault(p.Id, (0m, 0m, new HashSet<Guid>()));
                return new ProjectOut(p.Id, p.Name, p.Status, h.Item3.Count, Math.Round(h.Item1, 2), Math.Round(h.Item2, 2), Math.Round(h.Item1 + h.Item2, 2), In(p.CreatedAt, pFrom, to), In(p.ClosedAt, pFrom, to));
            }).OrderByDescending(p => p.Total).ThenBy(p => p.Name));
            data.Chargebacks.AddRange(await db.Chargebacks.AsNoTracking().Where(c => c.Status == ChargebackStatus.Active && c.CreatedAt >= pFrom && c.CreatedAt < to).OrderBy(c => c.Seq)
                .Select(c => new CbOut(c.Id, c.Seq, c.Title, c.Supplier, c.TotalHours, c.Total)).ToListAsync());
            data.Forms.AddRange(await db.FilledForms.AsNoTracking().Where(f => (f.SubmittedAt >= pFrom && f.SubmittedAt < to) || (f.SignedOffAt >= pFrom && f.SignedOffAt < to))
                .OrderBy(f => f.SubmittedAt).Join(db.FormTemplates, f => f.TemplateId, t => t.Id, (f, t) => new FormOut(f.Id, t.Title, f.Reference, f.Status, f.SubmittedAt, f.SignedOffAt)).ToListAsync());
            data.Summary.AddRange([new("Work orders opened", orders.Count(o => o.OpenedIn), "count"), new("Work orders closed", closedIn.Count, "count"), new("Work orders cancelled", orders.Count(o => o.CancelledIn), "count"),
                new("Average days to close", avgDays, "days")]);
            data.Summary.AddRange(hoursKv);
            data.Summary.AddRange([new("Projects active", data.Projects.Count, "count"), new("Chargebacks made", data.Chargebacks.Count, "count"),
                new("Chargeback totals", data.Chargebacks.Any(c => c.Total != null) ? data.Chargebacks.Sum(c => c.Total ?? 0) : null, "money"),
                new("Forms submitted", data.Forms.Count(f => In(f.SubmittedAt, pFrom, to)), "count"), new("Forms signed off", data.Forms.Count(f => In(f.SignedOffAt, pFrom, to)), "count")]);
        }
        return data;
    }

    /// <summary>Hours per calendar day in the report's time zone. Entries that run past midnight are split; crew sessions count on the day they start.</summary>
    public static List<HoursRow> Days(IEnumerable<TimeRow> counted, IEnumerable<CrewRow> sessions, TimeZoneInfo zone, DateTime pFrom, DateTime to)
    {
        var people = new SortedDictionary<DateOnly, (decimal h, int n)>();
        var crew = new SortedDictionary<DateOnly, decimal>();
        foreach (var t in counted)
        {
            var s = t.StartedAt; var e = t.EndedAt!.Value;
            var first = true;
            while (s < e)
            {
                var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(s, DateTimeKind.Utc), zone);
                var day = DateOnly.FromDateTime(local);
                var nextLocal = local.Date.AddDays(1);
                var nextUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(nextLocal, DateTimeKind.Unspecified), zone);
                var end = e < nextUtc ? e : nextUtc;
                var cur = people.GetValueOrDefault(day);
                people[day] = (cur.h + (decimal)(end - s).TotalMinutes / 60m, cur.n + (first ? 1 : 0));
                first = false;
                s = end;
            }
        }
        foreach (var c in sessions)
        {
            var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(c.StartedAt, DateTimeKind.Utc), zone));
            crew[day] = crew.GetValueOrDefault(day) + Rollup.CrewHours(c);
        }
        return people.Keys.Union(crew.Keys).Distinct().OrderBy(d => d).Select(d =>
        {
            var p = Math.Round(people.GetValueOrDefault(d).h, 2); var c = Math.Round(crew.GetValueOrDefault(d), 2);
            return new HoursRow(d.ToString("yyyy-MM-dd"), d.DayOfWeek.ToString(), people.GetValueOrDefault(d).n, p, c, p + c);
        }).ToList();
    }
}
