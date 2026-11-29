using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;

namespace Torqd.Api.Work;

/// <summary>Running clocks. One per person: starting a new one stops the one before it.</summary>
public static class WorkClock
{
    public static async Task<TimeEntry> StartAsync(TorqdDb db, User me, Guid? workOrderId, string? activity, Guid? projectId = null)
    {
        var now = DateTime.UtcNow;
        var running = await db.TimeEntries.FirstOrDefaultAsync(t => t.UserId == me.Id && t.EndedAt == null);
        if (running is not null && running.WorkOrderId == workOrderId && workOrderId is not null) return running;
        if (running is not null && workOrderId is null && projectId is not null && running.ProjectId == projectId) return running;
        if (running is not null) { running.EndedAt = now; running.UpdatedAt = now; await db.SaveChangesAsync(); }
        var entry = new TimeEntry { UserId = me.Id, UserName = me.DisplayName, WorkOrderId = workOrderId, ProjectId = workOrderId is null ? projectId : null, Activity = activity, StartedAt = now, Source = "clock" };
        db.TimeEntries.Add(entry);
        await db.SaveChangesAsync();
        return entry;
    }

    public static async Task<int> StopMineAsync(TorqdDb db, Guid userId, Guid? workOrderId = null)
    {
        var now = DateTime.UtcNow;
        var q = db.TimeEntries.Where(t => t.UserId == userId && t.EndedAt == null);
        if (workOrderId is { } w) q = q.Where(t => t.WorkOrderId == w);
        var list = await q.ToListAsync();
        foreach (var t in list) { t.EndedAt = now; t.UpdatedAt = now; }
        await db.SaveChangesAsync();
        return list.Count;
    }

    /// <summary>Stops every clock running on an order (hold, close, cancel).</summary>
    public static async Task StopAllOnAsync(TorqdDb db, Guid workOrderId)
    {
        var now = DateTime.UtcNow;
        var list = await db.TimeEntries.Where(t => t.WorkOrderId == workOrderId && t.EndedAt == null).ToListAsync();
        foreach (var t in list) { t.EndedAt = now; t.UpdatedAt = now; }
        await db.SaveChangesAsync();
    }

    public static double Minutes(TimeEntry t, DateTime now) => ((t.EndedAt ?? now) - t.StartedAt).TotalMinutes;
}
