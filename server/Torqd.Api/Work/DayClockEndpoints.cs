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
}

public static class DayClockEndpoints
{
    public static void MapDayClock(this WebApplication app)
    {
        var g = app.MapGroup("/api/day");

        g.MapGet("", async (TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            var since = DateTime.UtcNow.AddHours(-36);
            var rows = await db.DayClock.AsNoTracking().Where(x => x.UserId == me.Id && (x.OutAt == null || x.InAt >= since)).OrderBy(x => x.InAt).ToListAsync();
            return Results.Ok(new { open = rows.FirstOrDefault(x => x.OutAt == null), entries = rows, serverNow = DateTime.UtcNow });
        }).RequireAny();

        g.MapPost("/in", async (TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            if (await db.DayClock.AnyAsync(x => x.UserId == me.Id && x.OutAt == null)) return Validate.Problem("You're already clocked in.", 409);
            db.DayClock.Add(new DayClockEntry { UserId = me.Id, UserName = me.DisplayName, InAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
            return Results.Ok();
        }).RequireAny();

        g.MapPost("/out", async (TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            var open = await db.DayClock.Where(x => x.UserId == me.Id && x.OutAt == null).ToListAsync();
            if (open.Count == 0) return Validate.Problem("You're not clocked in.", 409);
            foreach (var x in open) x.OutAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok();
        }).RequireAny();

        // Everyone's day clock for a range, for whoever manages time.
        g.MapGet("/team", async (DateTime? from, DateTime? to, TorqdDb db) =>
        {
            var f = (from ?? DateTime.UtcNow.Date.AddDays(-7)).ToUniversalTime(); var t = (to ?? DateTime.UtcNow.AddDays(1)).ToUniversalTime();
            return Results.Ok(await db.DayClock.AsNoTracking().Where(x => x.InAt < t && (x.OutAt ?? DateTime.UtcNow) >= f).OrderBy(x => x.UserName).ThenBy(x => x.InAt).ToListAsync());
        }).RequireAny(Permissions.TimeManage);
    }
}
