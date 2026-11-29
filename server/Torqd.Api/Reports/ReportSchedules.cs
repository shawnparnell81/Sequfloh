using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Files;
using Torqd.Api.Services;

namespace Torqd.Api.Reports;

public record ScheduleSave(string Frequency, int? DayOfWeek, int? DayOfMonth, int Hour, string Period, string Format, List<Guid>? Recipients, bool IsActive);

/// <summary>Scheduled reports: when a saved report runs by itself, the period it covers, and who gets it.</summary>
public static class ReportSchedules
{
    public static TimeZoneInfo Zone(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { return TimeZoneInfo.Utc; }
    }

    /// <summary>The first run time after <paramref name="afterUtc"/>, at the schedule's hour in the report's time zone.</summary>
    public static DateTime NextRun(ReportSchedule s, TimeZoneInfo tz, DateTime afterUtc)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(afterUtc, DateTimeKind.Utc), tz);
        var day = local.Date;
        for (var i = 0; i < 400; i++, day = day.AddDays(1))
        {
            var fits = s.Frequency switch
            {
                ScheduleFrequency.Daily => true,
                ScheduleFrequency.Weekly => (int)day.DayOfWeek == s.DayOfWeek,
                _ => day.Day == s.DayOfMonth,
            };
            if (!fits) continue;
            var at = DateTime.SpecifyKind(day.AddHours(s.Hour), DateTimeKind.Unspecified);
            if (tz.IsInvalidTime(at)) at = at.AddHours(1);
            var utc = TimeZoneInfo.ConvertTimeToUtc(at, tz);
            if (utc > afterUtc) return utc;
        }
        return afterUtc.AddDays(1);
    }

    /// <summary>For "previous": the whole day, week (Monday to Sunday) or month that finished before the run, in the report's zone.</summary>
    public static (DateTime StartUtc, DateTime EndUtc, string Label) PreviousPeriod(string frequency, TimeZoneInfo tz, DateTime runUtc)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(runUtc, DateTimeKind.Utc), tz).Date;
        DateTime start, end; string label;
        switch (frequency)
        {
            case ScheduleFrequency.Daily:
                start = local.AddDays(-1); end = local; label = DateFormats.Day(start); break;
            case ScheduleFrequency.Weekly:
                var monday = local.AddDays(-(((int)local.DayOfWeek + 6) % 7));
                start = monday.AddDays(-7); end = monday; label = $"{DateFormats.Day(start)} – {DateFormats.Day(end.AddDays(-1))}"; break;
            default:
                end = new DateTime(local.Year, local.Month, 1); start = end.AddMonths(-1);
                label = start.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture); break;
        }
        DateTime U(DateTime d) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(d, DateTimeKind.Unspecified), tz);
        return (U(start), U(end), label);
    }

    public static string Describe(ReportSchedule s)
    {
        var hour = new DateTime(2000, 1, 1, s.Hour, 0, 0).ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture);
        var when = s.Frequency switch
        {
            ScheduleFrequency.Daily => "Every day",
            ScheduleFrequency.Weekly => $"Every {(DayOfWeek)s.DayOfWeek}",
            _ => $"Monthly on day {s.DayOfMonth}",
        };
        return $"{when} at {hour}";
    }

    /// <summary>Runs one schedule now: makes the file, keeps it on the report, and emails it when email is set up.</summary>
    public static async Task<ReportRun?> RunAsync(TorqdDb db, IFileStore store, IEmailSender email, ReportSchedule s, DateTime nowUtc, CancellationToken ct)
    {
        var r = await db.SavedReports.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s.ReportId, ct);
        var tz = Zone(r?.TimeZone ?? "UTC");
        s.LastRunAt = nowUtc;
        s.NextRunAt = NextRun(s, tz, nowUtc);
        if (r is null) { s.IsActive = false; s.LastResult = "The report no longer exists."; await db.SaveChangesAsync(ct); return null; }
        if (r.Status == ChargebackStatus.Cancelled) { s.LastResult = "Skipped: the report is cancelled."; await db.SaveChangesAsync(ct); return null; }

        var copy = r;
        if (s.Period == "previous")
        {
            var (start, end, label) = PreviousPeriod(s.Frequency, tz, nowUtc);
            copy = new SavedReport
            {
                Id = r.Id, Kind = r.Kind, Seq = r.Seq, Title = r.Title, PeriodStart = start, PeriodEnd = end, PeriodLabel = label, TimeZone = r.TimeZone,
                FilterTypeId = r.FilterTypeId, FilterLineId = r.FilterLineId, FilterProjectId = r.FilterProjectId, FilterUserId = r.FilterUserId, FilterStatus = r.FilterStatus,
                Notes = r.Notes, Sections = r.Sections, Status = r.Status, CreatedAt = r.CreatedAt, CreatedByName = r.CreatedByName,
            };
        }
        var (bytes, type, name) = await ReportEndpoints.ExportAsync(db, copy, s.Format);
        var key = StorageKeys.New();
        await store.PutAsync(key, new MemoryStream(bytes), type, ct);
        var run = new ReportRun { ReportId = r.Id, RanAt = nowUtc, PeriodLabel = copy.PeriodLabel, FileName = name, StorageKey = key, ContentType = type, Size = bytes.Length };

        var ids = s.Recipients.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => Guid.TryParse(x, out var g) ? g : Guid.Empty).ToList();
        var to = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id) && u.IsActive).Select(u => u.Email).ToListAsync(ct);
        if (to.Count == 0) run.Result = "Saved here. No one is set to receive it.";
        else if (!email.Configured) run.Result = "Saved here. Email isn't set up, so nothing was sent.";
        else
        {
            try
            {
                var body = $"{ReportKind.Label(r.Kind)} {r.Seq}: {r.Title}\nPeriod: {copy.PeriodLabel}\nMade {DateFormats.DateTime(nowUtc)} (UTC) from TORQ'D's own records.\n\nThe report is attached.\n";
                await email.SendAsync(to, $"{ReportKind.Label(r.Kind)} {r.Seq} · {copy.PeriodLabel}", body, [new EmailAttachment(name, bytes, type)], ct);
                run.Emailed = to.Count;
                run.Result = $"Saved here and emailed to {to.Count}.";
            }
            catch (Exception e) { run.Result = $"Saved here. The email couldn't be sent ({e.GetType().Name})."; }
        }
        db.ReportRuns.Add(run);
        s.LastResult = run.Result;
        await db.SaveChangesAsync(ct);
        return run;
    }
}

public static class ReportScheduleEndpoints
{
    static object Dto(ReportSchedule s, string tz) => new
    {
        s.Id, s.Frequency, s.DayOfWeek, s.DayOfMonth, s.Hour, s.Period, s.Format, recipients = s.Recipients.Split(',', StringSplitOptions.RemoveEmptyEntries),
        s.IsActive, s.NextRunAt, s.LastRunAt, s.LastResult, s.UpdatedAt, s.UpdatedByName, text = ReportSchedules.Describe(s), timeZone = tz,
    };

    public static void Map(RouteGroupBuilder g)
    {
        g.MapGet("/{id:guid}/schedule", async (Guid id, TorqdDb db, IEmailSender email) =>
        {
            var r = await db.SavedReports.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            var s = await db.ReportSchedules.AsNoTracking().FirstOrDefaultAsync(x => x.ReportId == id);
            var runs = await db.ReportRuns.AsNoTracking().Where(x => x.ReportId == id).OrderByDescending(x => x.RanAt).Take(20)
                .Select(x => new { x.Id, x.RanAt, x.PeriodLabel, x.FileName, x.Size, x.Emailed, x.Result }).ToListAsync();
            return Results.Ok(new { schedule = s is null ? null : Dto(s, r.TimeZone), runs, emailConfigured = email.Configured, timeZone = r.TimeZone });
        }).RequireAny(Permissions.ReportsView);

        g.MapPut("/{id:guid}/schedule", async (Guid id, ScheduleSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var r = await db.SavedReports.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            if (!ScheduleFrequency.All.Contains(req.Frequency)) return Validate.Problem("Pick daily, weekly or monthly.");
            if (req.Hour is < 0 or > 23) return Validate.Problem("Pick an hour of the day.");
            if (req.Frequency == ScheduleFrequency.Weekly && req.DayOfWeek is not (>= 0 and <= 6)) return Validate.Problem("Pick the day of the week.");
            if (req.Frequency == ScheduleFrequency.Monthly && req.DayOfMonth is not (>= 1 and <= 28)) return Validate.Problem("Pick a day of the month from 1 to 28.");
            if (req.Period is not ("previous" or "report")) return Validate.Problem("Pick which period each run covers.");
            if (req.Format is not ("xlsx" or "csv")) return Validate.Problem("Pick Excel or CSV.");
            var ids = (req.Recipients ?? []).Distinct().ToList();
            if (ids.Count > 50) return Validate.Problem("Up to 50 people can get a scheduled report.");
            if (await db.Users.CountAsync(u => ids.Contains(u.Id)) != ids.Count) return Validate.Problem("One of the people doesn't exist.");
            var s = await db.ReportSchedules.FirstOrDefaultAsync(x => x.ReportId == id);
            var me = (await current.GetAsync())?.DisplayName;
            if (s is null) { s = new ReportSchedule { ReportId = id, CreatedByName = me }; db.ReportSchedules.Add(s); }
            s.Frequency = req.Frequency; s.DayOfWeek = req.DayOfWeek ?? 1; s.DayOfMonth = req.DayOfMonth ?? 1; s.Hour = req.Hour;
            s.Period = req.Period; s.Format = req.Format; s.Recipients = string.Join(",", ids); s.IsActive = req.IsActive;
            s.UpdatedAt = DateTime.UtcNow; s.UpdatedByName = me;
            s.NextRunAt = ReportSchedules.NextRun(s, ReportSchedules.Zone(r.TimeZone), DateTime.UtcNow);
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "report", id.ToString(), $"Scheduled {ReportKind.Label(r.Kind)} {r.Seq}: {ReportSchedules.Describe(s)}");
            return Results.Ok(Dto(s, r.TimeZone));
        }).RequireAny(Permissions.ReportsSchedule);

        g.MapDelete("/{id:guid}/schedule", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var s = await db.ReportSchedules.FirstOrDefaultAsync(x => x.ReportId == id);
            if (s is null) return Results.NotFound();
            db.ReportSchedules.Remove(s);
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "report", id.ToString(), "Removed the report's schedule");
            return Results.NoContent();
        }).RequireAny(Permissions.ReportsSchedule);

        g.MapPost("/{id:guid}/schedule/run-now", async (Guid id, TorqdDb db, IFileStore store, IEmailSender email, CancellationToken ct) =>
        {
            var s = await db.ReportSchedules.FirstOrDefaultAsync(x => x.ReportId == id, ct);
            if (s is null) return Validate.Problem("Set a schedule first.");
            var run = await ReportSchedules.RunAsync(db, store, email, s, DateTime.UtcNow, ct);
            return run is null ? Validate.Problem(s.LastResult ?? "It didn't run.", 409) : Results.Ok(new { run.Id, run.FileName, run.PeriodLabel, run.Result, run.Emailed });
        }).RequireAny(Permissions.ReportsSchedule);

        g.MapGet("/runs/{runId:guid}/download", async (Guid runId, TorqdDb db, IFileStore store, CancellationToken ct) =>
        {
            var run = await db.ReportRuns.AsNoTracking().FirstOrDefaultAsync(x => x.Id == runId, ct);
            if (run is null) return Results.NotFound();
            return Results.File(await store.OpenReadAsync(run.StorageKey, ct), run.ContentType, run.FileName);
        }).RequireAny(Permissions.ReportsView);
    }
}

/// <summary>Checks once a minute for scheduled reports that are due. Runs inside the app, so there's no extra service to pay for.</summary>
public class ReportScheduler(IServiceScopeFactory scopes, ILogger<ReportScheduler> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<TorqdDb>();
                var store = scope.ServiceProvider.GetRequiredService<IFileStore>();
                var email = scope.ServiceProvider.GetRequiredService<IEmailSender>();
                var now = DateTime.UtcNow;
                foreach (var s in await db.ReportSchedules.Where(x => x.IsActive && x.NextRunAt <= now).OrderBy(x => x.NextRunAt).Take(20).ToListAsync(stop))
                    await ReportSchedules.RunAsync(db, store, email, s, now, stop);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception e) { log.LogWarning(e, "Scheduled reports check failed"); }
        } while (await timer.WaitForNextTickAsync(stop));
    }
}
