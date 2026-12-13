using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;

namespace Torqd.Api.Work;

/// <summary>Clock in and out for the day. Separate from job time. Open to every signed-in person.</summary>
public class DayClockEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string UserName { get; set; } = "";
    public DateTime InAt { get; set; }
    public DateTime? OutAt { get; set; }
    /// <summary>The person chose Working late, so the day clock stays open past the end time, up to the Admin's cap.</summary>
    public bool WorkingLate { get; set; }
    /// <summary>The clock closed itself at the end time (or the cap) because the person didn't clock out.</summary>
    public bool AutoClosed { get; set; }
}

/// <summary>Day clock end-of-day rules from Admin · Settings · Day clock. Everything is off until an Admin turns "End the day automatically" on.</summary>
public static class DayClockRules
{
    static readonly TimeZoneInfo Eastern = Zone();
    static TimeZoneInfo Zone() { try { return TimeZoneInfo.FindSystemTimeZoneById("America/New_York"); } catch { return TimeZoneInfo.Utc; } }

    public record Rule(bool AutoEnd, TimeOnly EndTime, int CapMinutes, int WarnMinutes, TimeZoneInfo? Zone = null);

    public static async Task<Rule> ReadAsync(TorqdDb db)
    {
        var s = await AppSettingsEndpoints.ReadAsync(db, "dayClock");
        var zone = await MoreSettings.ClockZoneAsync(db);
        return new Rule((bool)s["autoEnd"], TimeOnly.TryParseExact((string)s["endTime"], "HH:mm", out var t) ? t : new TimeOnly(16, 0), (int)s["hardCapMinutes"], (int)s["warnMinutes"], zone);
    }

    /// <summary>The end time that applies to an entry: the first end time after the person clocked in.</summary>
    public static DateTime EndFor(DateTime inAtUtc, Rule r)
    {
        var zone = r.Zone ?? Eastern;
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(inAtUtc, DateTimeKind.Utc), zone);
        var end = local.Date + r.EndTime.ToTimeSpan();
        if (end <= local) end = end.AddDays(1);
        if (zone.IsInvalidTime(end)) end = end.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(end, DateTimeKind.Unspecified), zone);
    }

    /// <summary>When an open entry closes by itself: the end time, or the cap after it when the person chose Working late.</summary>
    public static DateTime DeadlineFor(DayClockEntry e, Rule r) => EndFor(e.InAt, r).AddMinutes(e.WorkingLate ? r.CapMinutes : 0);

    /// <summary>Closes every open entry whose deadline has passed, stamping the deadline as the clock-out time. Does nothing while the switch is off.</summary>
    public static async Task<Rule> CloseDueAsync(TorqdDb db, Guid? userId = null)
    {
        var rule = await ReadAsync(db);
        if (!rule.AutoEnd) return rule;
        var now = DateTime.UtcNow;
        var open = await db.DayClock.Where(x => x.OutAt == null && (userId == null || x.UserId == userId)).ToListAsync();
        var any = false;
        foreach (var e in open)
        {
            var deadline = DeadlineFor(e, rule);
            if (deadline <= now) { e.OutAt = deadline; e.AutoClosed = true; any = true; }
        }
        if (any) await db.SaveChangesAsync();
        return rule;
    }
}

public static class DayClockEndpoints
{
    public static void MapDayClock(this WebApplication app)
    {
        var g = app.MapGroup("/api/day");

        g.MapGet("", async (TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            var rule = await DayClockRules.CloseDueAsync(db, me.Id);
            var since = DateTime.UtcNow.AddHours(-36);
            var rows = await db.DayClock.AsNoTracking().Where(x => x.UserId == me.Id && (x.OutAt == null || x.InAt >= since)).OrderBy(x => x.InAt).ToListAsync();
            var open = rows.FirstOrDefault(x => x.OutAt == null);
            // Only sent while the switch is on, so the day strip stays as it was when it's off.
            object? ends = rule.AutoEnd && open is not null
                ? new { endsAt = DayClockRules.EndFor(open.InAt, rule), closesAt = DayClockRules.DeadlineFor(open, rule), warnMinutes = rule.WarnMinutes, canWorkLate = rule.CapMinutes > 0 } : null;
            return Results.Ok(new { open, entries = rows, serverNow = DateTime.UtcNow, autoEnd = ends });
        }).RequireAny();

        g.MapPost("/in", async (TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            await DayClockRules.CloseDueAsync(db, me.Id);
            if (await db.DayClock.AnyAsync(x => x.UserId == me.Id && x.OutAt == null)) return Validate.Problem("You're already clocked in.", 409);
            db.DayClock.Add(new DayClockEntry { UserId = me.Id, UserName = me.DisplayName, InAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
            return Results.Ok();
        }).RequireAny();

        g.MapPost("/out", async (TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            await DayClockRules.CloseDueAsync(db, me.Id);
            var open = await db.DayClock.Where(x => x.UserId == me.Id && x.OutAt == null).ToListAsync();
            if (open.Count == 0) return Validate.Problem("You're not clocked in.", 409);
            foreach (var x in open) x.OutAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok();
        }).RequireAny();

        // "Working late": keep today's day clock open past the end time, up to the cap set in Admin · Settings · Day clock.
        g.MapPost("/working-late", async (TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            var rule = await DayClockRules.CloseDueAsync(db, me.Id);
            if (!rule.AutoEnd) return Validate.Problem("The day clock doesn't end automatically, so there's nothing to extend.", 409);
            if (rule.CapMinutes <= 0) return Validate.Problem("Working late isn't turned on.", 409);
            var open = await db.DayClock.FirstOrDefaultAsync(x => x.UserId == me.Id && x.OutAt == null);
            if (open is null) return Validate.Problem("You're not clocked in.", 409);
            open.WorkingLate = true;
            await db.SaveChangesAsync();
            return Results.Ok(new { closesAt = DayClockRules.DeadlineFor(open, rule) });
        }).RequireAny();

        // Day clock for the people whose time the signed-in person can see.
        g.MapGet("/team", async (DateTime? from, DateTime? to, TorqdDb db, CurrentUser current) =>
        {
            var access = await TimeAccess.ForAsync(db, current);
            if (!access.CanManageTeam) return Validate.Problem("You can only see your own day clock.", 403);
            await DayClockRules.CloseDueAsync(db);
            var f = (from ?? DateTime.UtcNow.Date.AddDays(-7)).ToUniversalTime(); var t = (to ?? DateTime.UtcNow.AddDays(1)).ToUniversalTime();
            var q = db.DayClock.AsNoTracking().Where(x => x.InAt < t && (x.OutAt ?? DateTime.UtcNow) >= f);
            if (!access.All)
            {
                var me = access.MeId;
                var ids = access.ManagedUserIds;
                q = q.Where(x => x.UserId == me || ids.Contains(x.UserId));
            }
            return Results.Ok(await q.OrderBy(x => x.UserName).ThenBy(x => x.InAt).ToListAsync());
        }).RequireAny();
    }
}
