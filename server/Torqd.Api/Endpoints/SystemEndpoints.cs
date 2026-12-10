using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Engineering;
using Torqd.Api.Services;

namespace Torqd.Api.Endpoints;

public static class SystemEndpoints
{
    public const string TabRestoreKey = "signin.tabRestoreMinutes";
    public const int TabRestoreDefault = 30;
    /// <summary>Render sets RENDER_GIT_COMMIT on each deploy; otherwise the time this process started.</summary>
    public static readonly string BuildVersion = Environment.GetEnvironmentVariable("RENDER_GIT_COMMIT") is { Length: > 0 } c ? c : DateTime.UtcNow.Ticks.ToString();

    public static async Task<int> TabRestoreMinutesAsync(TorqdDb db) =>
        int.TryParse(await db.Settings.Where(x => x.Key == TabRestoreKey).Select(x => x.Value).FirstOrDefaultAsync(), out var m) ? m : TabRestoreDefault;

    public static void MapSystem(this WebApplication app)
    {
        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

        // The build this server runs, for the update banner. Anonymous and never cached.
        app.MapGet("/api/version", (HttpContext c) => { c.Response.Headers.CacheControl = "no-store"; return Results.Ok(new { version = BuildVersion }); });

        app.MapGet("/api/config", async (IOptions<DocumentServerOptions> docs, IOptions<AssistantOptions> ask, TorqdDb db, DocumentApproval approvals) => new
        {
            appName = "TORQ'D",
            documentServer = new { configured = docs.Value.Configured },
            assistant = new { enabled = ask.Value.Enabled, dailyLimit = ask.Value.DailyLimit },
            tabRestoreMinutes = await TabRestoreMinutesAsync(db),
            approvalAreas = await approvals.FlagsAsync(),
            importsEnabled = await ImportSwitch.OnAsync(db),
        }).RequireAny();

        // ---------- Sign-in: how long open tabs are kept for the next sign-in (Admin sets; default 30 minutes) ----------
        app.MapGet("/api/admin/signin-settings", async (TorqdDb db) => new { tabRestoreMinutes = await TabRestoreMinutesAsync(db) })
            .RequireAny(Permissions.SignInSettings);
        app.MapPut("/api/admin/signin-settings", async (SignInSettingsRequest req, TorqdDb db, AuditTrail audit) =>
        {
            if (req.TabRestoreMinutes is < 0 or > 1440) return Validate.Problem("Pick between 0 and 1440 minutes (24 hours). 0 means tabs never come back.");
            var s = await db.Settings.FirstOrDefaultAsync(x => x.Key == TabRestoreKey);
            if (s is null) db.Settings.Add(new AppSetting { Key = TabRestoreKey, Value = req.TabRestoreMinutes.ToString() }); else s.Value = req.TabRestoreMinutes.ToString();
            await db.SaveChangesAsync();
            await audit.RecordAsync("setting", "signin", TabRestoreKey, $"Set tab restore to {req.TabRestoreMinutes} minutes");
            return Results.Ok(new { tabRestoreMinutes = req.TabRestoreMinutes });
        }).RequireAny(Permissions.SignInSettings);

        app.MapPost("/api/assistant/ask", (AskRequest req, IOptions<AssistantOptions> ask) =>
            ask.Value.Enabled
                ? Validate.Problem("Ask is set up but answers arrive in a later phase.", 501)
                : Validate.Problem("Ask is off until an Admin adds an assistant key.", 503))
            .RequireAny();

        // ---------- Change history (always on; nobody can switch it off, edit it or delete it) ----------
        app.MapGet("/api/admin/audit/settings", () => new { enabled = true, alwaysOn = true })
            .RequireAny(Permissions.AuditManage);

        // The whole history, newest first. Filters: record type, text in the summary or person, and a date range.
        app.MapGet("/api/admin/audit", async (TorqdDb db, int? take, string? type, string? q, DateTime? from, DateTime? to) =>
        {
            var rows = db.AuditEntries.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(type)) rows = rows.Where(a => a.EntityType == type);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{EscapeLike(q.Trim())}%";
                rows = rows.Where(a => EF.Functions.ILike(a.Summary, like, "\\") || (a.UserName != null && EF.Functions.ILike(a.UserName, like, "\\")) || (a.Changes != null && EF.Functions.ILike(a.Changes, like, "\\")));
            }
            if (from is { } f) rows = rows.Where(a => a.At >= DateTime.SpecifyKind(f, DateTimeKind.Utc));
            if (to is { } t) rows = rows.Where(a => a.At < DateTime.SpecifyKind(t, DateTimeKind.Utc).AddDays(1));
            var list = await rows.OrderByDescending(a => a.At).ThenByDescending(a => a.Id).Take(Math.Clamp(take ?? 200, 1, 1000)).ToListAsync();
            return list.Select(AuditView.Of);
        }).RequireAny(Permissions.AuditManage);

        // One record's change history, newest first: the record itself and the parts that belong to it (a work order's crew and parts).
        app.MapGet("/api/history", async (string type, string id, TorqdDb db, CurrentUser current, int? take) =>
        {
            // People, roles and settings history is for whoever may open the Audit trail.
            if (type is "user" or "role" or "setting" or "settings" or "invite" or "company" && !await current.HasAsync(Permissions.AuditManage)) return Results.Forbid();
            var list = await db.AuditEntries.AsNoTracking()
                .Where(a => (a.EntityType == type && a.EntityId == id) || (a.ParentType == type && a.ParentId == id))
                .OrderByDescending(a => a.At).ThenByDescending(a => a.Id).Take(Math.Clamp(take ?? 200, 1, 1000)).ToListAsync();
            return Results.Ok(list.Select(AuditView.Of));
        }).RequireAny();

        // ---------- Global search / scan lookup ----------
        app.MapGet("/api/search", async (string? q, TorqdDb db, CurrentUser current) =>
        {
            var term = (q ?? "").Trim();
            if (term.Length == 0) return Results.Ok(Array.Empty<object>());
            var perms = await current.PermissionsAsync();
            var like = $"%{EscapeLike(term)}%";
            var results = new List<SearchHit>();

            if (perms.Contains(Permissions.UsersView) || perms.Contains(Permissions.UsersManage))
            {
                var found = await db.Users.AsNoTracking()
                    .Where(u => EF.Functions.ILike(u.DisplayName, like, "\\") || EF.Functions.ILike(u.Email, like, "\\"))
                    .OrderBy(u => u.DisplayName).Take(20).ToListAsync();
                results.AddRange(found.Select(u => new SearchHit("user", u.DisplayName, u.Email, $"/admin/users/{u.Id}",
                    string.Equals(u.Email, term, StringComparison.OrdinalIgnoreCase))));
            }
            if (perms.Contains(Permissions.RolesManage) || perms.Contains(Permissions.UsersView))
            {
                var found = await db.Roles.AsNoTracking().Where(r => EF.Functions.ILike(r.Name, like, "\\"))
                    .OrderBy(r => r.Name).Take(20).ToListAsync();
                results.AddRange(found.Select(r => new SearchHit("role", r.Name, r.Description ?? "", $"/admin/roles/{r.Id}",
                    string.Equals(r.Name, term, StringComparison.OrdinalIgnoreCase))));
            }
            if (perms.Contains(Permissions.FilesView))
            {
                var folders = await db.Folders.AsNoTracking().Where(f => EF.Functions.ILike(f.Name, like, "\\"))
                    .OrderBy(f => f.NameKey).Take(20).ToListAsync();
                results.AddRange(folders.Select(f => new SearchHit("folder", f.Name, "Folder", $"/files/folder/{f.Id}",
                    string.Equals(f.Name, term, StringComparison.OrdinalIgnoreCase))));
                var found = await db.Files.AsNoTracking().Where(f => f.Scope == FileScope.Files && f.ArchivedAt == null && EF.Functions.ILike(f.Name, like, "\\"))
                    .OrderBy(f => f.NameKey).Take(30).ToListAsync();
                results.AddRange(found.Select(f => new SearchHit("file", f.Name, $"Version {f.CurrentVersion}", $"/files/file/{f.Id}",
                    string.Equals(f.Name, term, StringComparison.OrdinalIgnoreCase))));
            }
            if (perms.Contains(Permissions.EngView))
            {
                var parts = await db.Parts.AsNoTracking().Where(p => EF.Functions.ILike(p.PartNumber, like, "\\") || EF.Functions.ILike(p.Description ?? "", like, "\\") || EF.Functions.ILike(p.DrawingNumber ?? "", like, "\\"))
                    .OrderBy(p => p.PartKey).Take(30).ToListAsync();
                results.AddRange(parts.Select(p => new SearchHit("part", p.PartNumber, p.Description ?? (p.DrawingNumber is null ? "Part" : $"Drawing number {p.DrawingNumber}"), $"/engineering/parts/{p.Id}",
                    string.Equals(p.PartNumber, term, StringComparison.OrdinalIgnoreCase))));
                var dwgs = await db.Drawings.AsNoTracking().Where(d => EF.Functions.ILike(d.DrawingNumber, like, "\\") || EF.Functions.ILike(d.Title ?? "", like, "\\"))
                    .OrderBy(d => d.NumberKey).Take(20).ToListAsync();
                results.AddRange(dwgs.Select(d => new SearchHit("drawing", d.DrawingNumber, d.Title ?? "Drawing", $"/engineering/drawings/{d.Id}",
                    string.Equals(d.DrawingNumber, term, StringComparison.OrdinalIgnoreCase))));
                var wis = await db.WorkInstructions.AsNoTracking().Where(w => EF.Functions.ILike(w.Number, like, "\\") || EF.Functions.ILike(w.Title, like, "\\"))
                    .OrderBy(w => w.NumberKey).Take(20).ToListAsync();
                results.AddRange(wis.Select(w => new SearchHit("wi", w.Number, w.Title, $"/engineering/wi/{w.Id}",
                    string.Equals(w.Number, term, StringComparison.OrdinalIgnoreCase))));
            }
            if (perms.Contains(Permissions.WoView))
            {
                var wos = await db.WorkOrders.AsNoTracking().Where(w => EF.Functions.ILike(w.Number, like, "\\") || EF.Functions.ILike(w.Title, like, "\\") || EF.Functions.ILike(w.PartNumber ?? "", like, "\\"))
                    .OrderByDescending(w => w.CreatedAt).Take(30).ToListAsync();
                results.AddRange(wos.Select(w => new SearchHit("wo", w.Number, $"{w.Status} · {w.Title}", $"/work-orders/{w.Id}",
                    string.Equals(w.Number, term, StringComparison.OrdinalIgnoreCase))));
            }
            if (perms.Contains(Permissions.FormsView))
            {
                var forms = await db.FormTemplates.AsNoTracking().Where(t => EF.Functions.ILike(t.Title, like, "\\") || EF.Functions.ILike(t.Category ?? "", like, "\\"))
                    .OrderBy(t => t.TitleKey).Take(20).ToListAsync();
                results.AddRange(forms.Select(t => new SearchHit("form", t.Title, t.IsRetired ? "Blank form · retired" : "Blank form", $"/forms/{t.Id}",
                    string.Equals(t.Title, term, StringComparison.OrdinalIgnoreCase))));
                var filled = await db.FilledForms.AsNoTracking().Where(f => f.Reference != null && EF.Functions.ILike(f.Reference, like, "\\"))
                    .Join(db.FormTemplates, f => f.TemplateId, t => t.Id, (f, t) => new { f.Id, f.Reference, f.Status, t.Title }).Take(20).ToListAsync();
                results.AddRange(filled.Select(f => new SearchHit("filled", f.Reference!, $"{f.Title} · {f.Status}", $"/forms/filled/{f.Id}",
                    string.Equals(f.Reference, term, StringComparison.OrdinalIgnoreCase))));
            }
            if (perms.Contains(Permissions.ProjectsView))
            {
                var projects = await db.Projects.AsNoTracking().Where(p => EF.Functions.ILike(p.Name, like, "\\") || EF.Functions.ILike(p.Reference ?? "", like, "\\") || EF.Functions.ILike(p.Customer ?? "", like, "\\"))
                    .OrderBy(p => p.NameKey).Take(20).ToListAsync();
                results.AddRange(projects.Select(p => new SearchHit("project", p.Name, $"Project · {p.Status}{(p.Reference is null ? "" : $" · {p.Reference}")}", $"/projects/{p.Id}",
                    string.Equals(p.Name, term, StringComparison.OrdinalIgnoreCase) || string.Equals(p.Reference, term, StringComparison.OrdinalIgnoreCase))));
            }
            if (perms.Contains(Permissions.ChargebacksView))
            {
                var cbs = await db.Chargebacks.AsNoTracking().Where(c => EF.Functions.ILike(c.Title, like, "\\") || EF.Functions.ILike(c.Supplier ?? "", like, "\\") || EF.Functions.ILike(c.WorkOrderNumber ?? "", like, "\\"))
                    .OrderByDescending(c => c.Seq).Take(20).ToListAsync();
                results.AddRange(cbs.Select(c => new SearchHit("chargeback", $"Chargeback {c.Seq}", $"{c.Title}{(c.Supplier is null ? "" : $" · {c.Supplier}")}", $"/reports/chargebacks/{c.Id}",
                    string.Equals(c.Title, term, StringComparison.OrdinalIgnoreCase))));
            }
            if (perms.Contains(Permissions.ReportsView))
            {
                var reps = await db.SavedReports.AsNoTracking().Where(r => EF.Functions.ILike(r.Title, like, "\\") || EF.Functions.ILike(r.PeriodLabel, like, "\\"))
                    .OrderByDescending(r => r.PeriodStart).Take(20).ToListAsync();
                results.AddRange(reps.Select(r => new SearchHit("report", $"{ReportKind.Label(r.Kind)} {r.Seq}", $"{r.Title} · {r.PeriodLabel}", $"/reports/r/{r.Id}",
                    string.Equals(r.Title, term, StringComparison.OrdinalIgnoreCase))));
            }
            // Messages: only conversations the person is in.
            if (perms.Contains(Permissions.MessagesUse) && await current.GetAsync() is { } meU)
            {
                var msgs = await db.Messages.AsNoTracking().Where(m => m.DeletedAt == null && m.Kind == MessageKind.Text && EF.Functions.ILike(m.Body, like, "\\")
                        && Torqd.Api.Messages.MessageEndpoints.Memberships(db, meU.Id).Any(cm => cm.ConversationId == m.ConversationId))
                    .OrderByDescending(m => m.CreatedAt).Take(20).Select(m => new { m.ConversationId, m.SenderName, m.Body, m.CreatedAt }).ToListAsync();
                results.AddRange(msgs.Select(m => new SearchHit("message", m.SenderName, m.Body.Length > 120 ? m.Body[..120] + "…" : m.Body, $"/messages/{m.ConversationId}", false)));
            }
            // Exact matches first so a scan lands on the record it names.
            results = results.OrderByDescending(r => r.Exact).ToList();
            return Results.Ok(results);
        }).RequireAny();
    }

    public record SearchHit(string Kind, string Title, string Detail, string Path, bool Exact);

    public static string EscapeLike(string s) => s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}

public record SignInSettingsRequest(int TabRestoreMinutes);
