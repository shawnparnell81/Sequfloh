using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Engineering;
using Torqd.Api.Forms;
using Torqd.Api.Messages;
using Torqd.Api.Services;

namespace Torqd.Api.Work;

/// <summary>One line in the bell. Key is stable per record and state, so the browser can remember what was already seen.</summary>
public record Notice(string Key, string Kind, string Title, string? Detail, string Link, DateTime? At);

/// <summary>
/// The bell: work assigned to you, overdue work, NCRs and failed FAIs waiting on a decision, unread @mentions, forms waiting for sign-off and time corrections to approve.
/// Worked out from the records each time, so nothing extra is stored and each line only shows to people whose permissions let them act on it.
/// </summary>
public static class NotificationEndpoints
{
    public const int PerKind = 50;
    private static readonly string[] OpenInspections = [InspStatus.Open, InspStatus.InProgress];
    /// <summary>How many unread messages containing "@your name" are checked for a real mention of you.</summary>
    private const int MentionScan = 2000;
    private static readonly Dictionary<string, int> KindOrder = new() { ["overdue"] = 0, ["decision"] = 1, ["review"] = 2, ["mention"] = 3, ["signoff"] = 4, ["approval"] = 5, ["assigned"] = 6 };

    public static void MapNotifications(this WebApplication app)
    {
        app.MapGet("/api/notifications", async (string? today, TorqdDb db, CurrentUser current) =>
        {
            var me = await current.GetAsync();
            if (me is null) return Results.Unauthorized();
            var perms = await current.PermissionsAsync();
            var day = DateOnly.TryParseExact(today, "yyyy-MM-dd", out var d) ? d : DateOnly.FromDateTime(DateTime.UtcNow);
            var meId = me.Id;
            var list = new List<Notice>();

            if (await MoreSettings.OnAsync(db, "pendingReview") && perms.Contains(Permissions.WiApprove))
            {
                var waiting = await db.WorkInstructions.AsNoTracking().Where(w => w.Status == WiStatus.InReview)
                    .OrderBy(w => w.UpdatedAt).Take(PerKind).Select(w => new { w.Id, w.Number, w.Title, w.UpdatedAt }).ToListAsync();
                foreach (var w in waiting)
                    list.Add(new($"review:wi:{w.Id}", "review", $"{w.Number} is waiting for approval", w.Title, $"/engineering/wi/{w.Id}", w.UpdatedAt));
            }

            if (perms.Contains(Permissions.WoView))
            {
                var allLate = perms.Contains(Permissions.WoEdit);
                var open = db.WorkOrders.AsNoTracking().Where(w => WoStatus.Open.Contains(w.Status))
                    .Select(w => new { w.Id, w.Number, w.Title, w.DueDate, w.CreatedAt, mine = db.WorkOrderCrew.Any(c => c.WorkOrderId == w.Id && c.UserId == meId) });
                var late = await open.Where(w => w.DueDate != null && w.DueDate < day && (w.mine || allLate))
                    .OrderBy(w => w.DueDate).Take(PerKind).ToListAsync();
                var assigned = await open.Where(w => w.mine && (w.DueDate == null || w.DueDate >= day))
                    .OrderByDescending(w => w.CreatedAt).Take(PerKind).ToListAsync();
                foreach (var w in late)
                    list.Add(new($"overdue:wo:{w.Id}:{w.DueDate:yyyy-MM-dd}", "overdue", $"{w.Number} is overdue", $"Due {w.DueDate:MM/dd/yyyy} · {w.Title}", $"/work-orders/{w.Id}", w.DueDate!.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)));
                foreach (var w in assigned)
                    list.Add(new($"assigned:wo:{w.Id}", "assigned", $"{w.Number} is assigned to you", w.Title, $"/work-orders/{w.Id}", w.CreatedAt));
            }

            if (perms.Contains(Permissions.InspView))
            {
                var allLate = perms.Contains(Permissions.InspManage);
                var open = db.InspectionRequests.AsNoTracking().Where(r => OpenInspections.Contains(r.Status))
                    .Select(r => new { r.Id, r.Number, r.PartNumber, r.RequestedDate, r.CreatedAt, mine = r.AssignedUserId == meId });
                var late = await open.Where(r => r.RequestedDate != null && r.RequestedDate < day && (r.mine || allLate))
                    .OrderBy(r => r.RequestedDate).Take(PerKind).ToListAsync();
                var assigned = await open.Where(r => r.mine && (r.RequestedDate == null || r.RequestedDate >= day))
                    .OrderByDescending(r => r.CreatedAt).Take(PerKind).ToListAsync();
                foreach (var r in late)
                    list.Add(new($"overdue:insp:{r.Id}:{r.RequestedDate:yyyy-MM-dd}", "overdue", $"{r.Number} is overdue", $"Needed by {r.RequestedDate:MM/dd/yyyy}{(r.PartNumber is null ? "" : $" · {r.PartNumber}")}", $"/inspections/{r.Id}", r.RequestedDate!.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)));
                foreach (var r in assigned)
                    list.Add(new($"assigned:insp:{r.Id}", "assigned", $"{r.Number} is assigned to you", r.PartNumber, $"/inspections/{r.Id}", r.CreatedAt));
            }

            if (perms.Contains(Permissions.NcrDecide) && perms.Contains(Permissions.NcrView))
            {
                var ncrs = await db.NcrRecords.AsNoTracking().Where(x => x.Repairable == null || x.Repairable == "Not sure")
                    .OrderBy(x => x.CreatedAt).Take(PerKind).Select(x => new { x.Id, x.Number, x.PartNumber, x.CreatedAt }).ToListAsync();
                list.AddRange(ncrs.Select(x => new Notice($"decision:ncr:{x.Id}", "decision", $"{x.Number} needs a repair decision", x.PartNumber, $"/m/ncr/{x.Id}", x.CreatedAt)));
            }

            if (perms.Contains(Permissions.FaiReview) && perms.Contains(Permissions.WoView))
            {
                var fai = await db.WorkOrders.AsNoTracking().Where(x => x.Status == WoStatus.FaiReview)
                    .OrderBy(x => x.FaiResultAt).Take(PerKind).Select(x => new { x.Id, x.Number, x.Title, x.FaiResultAt }).ToListAsync();
                list.AddRange(fai.Select(x => new Notice($"decision:fai:{x.Id}:{x.FaiResultAt:yyyyMMddHHmmss}", "decision", $"{x.Number} failed FAI and needs a decision", x.Title, $"/work-orders/{x.Id}", x.FaiResultAt)));
            }

            if (perms.Contains(Permissions.FormsSignOff) && perms.Contains(Permissions.FormsView))
            {
                var forms = await db.FilledForms.AsNoTracking().Where(f => f.Status == FilledStatus.Submitted && f.LockedAt == null)
                    .OrderBy(f => f.SubmittedAt).Take(PerKind)
                    .Select(f => new { f.Id, f.Reference, f.SubmittedAt, f.SubmittedByName, title = db.FormTemplates.Where(t => t.Id == f.TemplateId).Select(t => t.Title).FirstOrDefault() })
                    .ToListAsync();
                list.AddRange(forms.Select(f => new Notice($"signoff:form:{f.Id}", "signoff", $"{f.title ?? "A form"} is waiting for sign-off",
                    string.Join(" · ", new[] { f.Reference, f.SubmittedByName }.Where(s => !string.IsNullOrWhiteSpace(s))), $"/forms/filled/{f.Id}", f.SubmittedAt)));
            }

            if (perms.Contains(Permissions.MessagesUse))
            {
                var longer = await db.Users.Where(u => u.Id != meId && u.DisplayName.StartsWith(me.DisplayName)).Select(u => u.DisplayName).ToListAsync();
                var mentions = (await MessageEndpoints.UnreadMentions(db, meId, me.DisplayName).OrderBy(m => m.CreatedAt).Take(MentionScan)
                    .Select(m => new { m.Id, m.ConversationId, m.SenderName, m.Body, m.CreatedAt }).ToListAsync())
                    .Where(m => MessageEndpoints.MentionedNames(m.Body, longer.Append(me.DisplayName)).Contains(me.DisplayName)).Take(PerKind).ToList();
                list.AddRange(mentions.Select(m => new Notice($"mention:msg:{m.Id}", "mention", $"{m.SenderName} mentioned you",
                    m.Body.Length > 120 ? m.Body[..120] + "…" : m.Body, $"/messages/{m.ConversationId}", m.CreatedAt)));
            }

            var access = await TimeAccess.ForAsync(db, current);
            if (access.All || access.ManagedUserIds.Count > 0)
            {
                var ids = access.ManagedUserIds;
                var all = access.All;
                var corr = await db.TimeCorrections.AsNoTracking()
                    .Where(c => c.Status == CorrectionStatus.Pending && c.UserId != meId && (all || ids.Contains(c.UserId)))
                    .OrderBy(c => c.CreatedAt).Take(PerKind).Select(c => new { c.Id, c.UserName, c.Reason, c.CreatedAt }).ToListAsync();
                list.AddRange(corr.Select(c => new Notice($"approval:time:{c.Id}", "approval", $"{c.UserName} asked to correct their time", c.Reason, "/time", c.CreatedAt)));
            }

            var items = list.OrderBy(n => KindOrder[n.Kind]).ThenBy(n => n.At).ToList();
            return Results.Ok(new { items, total = items.Count });
        }).RequireAny();
    }
}
