using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Projects;
using Torqd.Api.Services;

namespace Torqd.Api.Reports;

public record ReportSave(string Kind, string Title, DateTime PeriodStart, DateTime PeriodEnd, string? PeriodLabel, string? TimeZone,
    Guid? FilterTypeId, Guid? FilterLineId, Guid? FilterProjectId, Guid? FilterUserId, string? FilterStatus, string? Notes, List<string>? Sections);

/// <summary>Monthly, time and work order reports: saved set-ups whose figures come from the records each time they're opened.</summary>
public static class ReportEndpoints
{
    public static void MapReports(WebApplication app)
    {
        var g = app.MapGroup("/api/reports");

        g.MapGet("", async (string? kind, string? status, string? q, TorqdDb db) =>
        {
            var c = db.SavedReports.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(kind)) c = c.Where(x => x.Kind == kind);
            if (!string.IsNullOrWhiteSpace(status)) c = c.Where(x => x.Status == status);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{SystemEndpoints.EscapeLike(q.Trim())}%";
                var n = int.TryParse(new string(q.Where(char.IsDigit).ToArray()), out var num) ? num : -1;
                c = c.Where(x => x.Seq == n || EF.Functions.ILike(x.Title, like, "\\") || EF.Functions.ILike(x.PeriodLabel, like, "\\") || EF.Functions.ILike(x.Notes ?? "", like, "\\"));
            }
            return Results.Ok(await c.OrderByDescending(x => x.PeriodStart).ThenByDescending(x => x.Seq).Take(1000).Select(x => new
            {
                x.Id, x.Kind, x.Seq, x.Title, x.PeriodLabel, x.PeriodStart, x.PeriodEnd, x.Status, x.CreatedAt, x.CreatedByName,
            }).ToListAsync());
        }).RequireAny(Permissions.ReportsView);

        g.MapGet("/filters", async (TorqdDb db, CurrentUser current) =>
        {
            var access = await TimeAccess.ForAsync(db, current);
            var people = db.Users.AsNoTracking().Where(u => u.IsActive || db.TimeEntries.Any(t => t.UserId == u.Id));
            if (!access.All) people = people.Where(u => u.Id == access.MeId || access.ManagedUserIds.Contains(u.Id));
            return Results.Ok(new
        {
            types = await db.WorkOrderTypes.AsNoTracking().OrderBy(t => t.SortOrder).Select(t => new { t.Id, t.Name }).ToListAsync(),
            lines = await db.ProductLines.AsNoTracking().OrderBy(l => l.NameKey).Select(l => new { l.Id, l.Name }).ToListAsync(),
            projects = await db.Projects.AsNoTracking().OrderBy(p => p.NameKey).Select(p => new { p.Id, p.Name, p.Status }).ToListAsync(),
            people = await people.OrderBy(u => u.DisplayName).Select(u => new { u.Id, name = u.DisplayName }).ToListAsync(),
            statuses = new[] { WoStatus.New, WoStatus.InWork, WoStatus.OnHold, WoStatus.Closed, WoStatus.Cancelled },
            sections = ReportSections.ByKind,
        });
        }).RequireAny(Permissions.ReportsView, Permissions.ReportsEdit);

        g.MapGet("/{id:guid}", async (Guid id, TorqdDb db, CurrentUser current) =>
        {
            var r = await db.SavedReports.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            return r is null ? Results.NotFound() : Results.Ok(await DetailAsync(db, r, await TimeUsersAsync(db, current, r.Kind)));
        }).RequireAny(Permissions.ReportsView);

        g.MapPost("", async (ReportSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            if (await CheckAsync(db, req, current) is { } err) return Validate.Problem(err);
            var me = (await current.GetAsync())!;
            var r = new SavedReport { Kind = req.Kind, CreatedById = me.Id, CreatedByName = me.DisplayName, UpdatedByName = me.DisplayName };
            Apply(r, req);
            if (req.Sections is null) r.Sections = string.Join(",", ReportSections.Defaults(r.Kind));
            await using var tx = await db.Database.BeginTransactionAsync();
            r.Seq = (await db.SavedReports.Where(x => x.Kind == r.Kind).MaxAsync(x => (int?)x.Seq) ?? 0) + 1;
            db.SavedReports.Add(r);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await audit.RecordAsync("create", "report", r.Id.ToString(), $"Created {ReportKind.Label(r.Kind)} {r.Seq} {r.Title}");
            return Results.Created($"/api/reports/{r.Id}", new { id = r.Id, seq = r.Seq });
        }).RequireAny(Permissions.ReportsEdit);

        g.MapPut("/{id:guid}", async (Guid id, ReportSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var r = await db.SavedReports.FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            if (r.Status == ChargebackStatus.Cancelled) return Validate.Problem("Reopen the report before editing it.", 409);
            if (req.Kind != r.Kind) return Validate.Problem("A report's kind can't change. Make a new report instead.");
            if (await CheckAsync(db, req, current) is { } err) return Validate.Problem(err);
            Apply(r, req);
            r.UpdatedAt = DateTime.UtcNow; r.UpdatedByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "report", id.ToString(), $"Edited {ReportKind.Label(r.Kind)} {r.Seq}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.ReportsEdit);

        g.MapPost("/{id:guid}/cancel", async (Guid id, CbReason req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var r = await db.SavedReports.FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            if (r.Status == ChargebackStatus.Cancelled) return Validate.Problem("This report is already cancelled.", 409);
            if (Validate.Required(req.Reason, "Reason", 500) is { } err) return Validate.Problem(err);
            r.Status = ChargebackStatus.Cancelled; r.CancelReason = req.Reason!.Trim(); r.CancelledAt = DateTime.UtcNow; r.CancelledByName = (await current.GetAsync())?.DisplayName;
            await db.SaveChangesAsync();
            await audit.RecordAsync("cancel", "report", id.ToString(), $"Cancelled {ReportKind.Label(r.Kind)} {r.Seq}: {r.CancelReason}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.ReportsEdit);

        g.MapPost("/{id:guid}/reopen", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var r = await db.SavedReports.FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            if (r.Status != ChargebackStatus.Cancelled) return Validate.Problem("Only a cancelled report can be reopened.", 409);
            r.Status = ChargebackStatus.Active; r.CancelReason = null; r.CancelledAt = null; r.CancelledByName = null;
            await db.SaveChangesAsync();
            await audit.RecordAsync("reopen", "report", id.ToString(), $"Reopened {ReportKind.Label(r.Kind)} {r.Seq}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.ReportsEdit);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, Torqd.Api.Files.IFileStore store, AuditTrail audit) =>
        {
            var r = await db.SavedReports.FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            var runKeys = await db.ReportRuns.Where(x => x.ReportId == id).Select(x => x.StorageKey).ToListAsync();
            db.SavedReports.Remove(r);
            await db.SaveChangesAsync();
            foreach (var k in runKeys) { try { await store.DeleteAsync(k, default); } catch { /* the record is gone; a stray stored copy is harmless */ } }
            await audit.RecordAsync("delete", "report", id.ToString(), $"Deleted {ReportKind.Label(r.Kind)} {r.Seq} {r.Title}");
            return Results.NoContent();
        }).RequireAny(Permissions.ReportsDelete);

        g.MapGet("/{id:guid}/export", async (Guid id, string? format, TorqdDb db, CurrentUser current) =>
        {
            var r = await db.SavedReports.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            var (bytes, type, name) = await ExportAsync(db, r, format == "csv" ? "csv" : "xlsx", await TimeUsersAsync(db, current, r.Kind));
            return Results.File(bytes, type, name);
        }).RequireAny(Permissions.ReportsView);

        ReportScheduleEndpoints.Map(g);
    }

    static void Apply(SavedReport r, ReportSave req)
    {
        r.Title = req.Title.Trim();
        r.PeriodStart = DateTime.SpecifyKind(req.PeriodStart.ToUniversalTime(), DateTimeKind.Utc);
        r.PeriodEnd = DateTime.SpecifyKind(req.PeriodEnd.ToUniversalTime(), DateTimeKind.Utc);
        r.PeriodLabel = ProjectEndpoints.Clean(req.PeriodLabel) ?? "";
        r.TimeZone = ProjectEndpoints.Clean(req.TimeZone) ?? "UTC";
        var monthly = r.Kind == ReportKind.Monthly;
        r.FilterTypeId = monthly ? null : req.FilterTypeId;
        r.FilterLineId = monthly ? null : req.FilterLineId;
        r.FilterProjectId = monthly ? null : req.FilterProjectId;
        r.FilterUserId = r.Kind == ReportKind.Time ? req.FilterUserId : null;
        r.FilterStatus = r.Kind == ReportKind.WorkOrders ? ProjectEndpoints.Clean(req.FilterStatus) : null;
        r.Notes = ProjectEndpoints.Clean(req.Notes);
        if (req.Sections is not null) r.Sections = string.Join(",", req.Sections.Where(s => ReportSections.Valid(r.Kind, s)).Distinct());
    }

    static async Task<string?> CheckAsync(TorqdDb db, ReportSave req, CurrentUser current)
    {
        if (!ReportKind.All.Contains(req.Kind)) return "Pick monthly, time or work order report.";
        if (Validate.Required(req.Title, "Title", 300) is { } e) return e;
        if (req.PeriodEnd <= req.PeriodStart) return "The period has to end after it starts.";
        if ((req.PeriodEnd - req.PeriodStart).TotalDays > 400) return "Reports cover up to 400 days.";
        if ((req.Notes?.Length ?? 0) > 8000) return "Notes are too long.";
        if (req.FilterTypeId is { } t && !await db.WorkOrderTypes.AnyAsync(x => x.Id == t)) return "That work order type doesn't exist.";
        if (req.FilterLineId is { } l && !await db.ProductLines.AnyAsync(x => x.Id == l)) return "That product line doesn't exist.";
        if (req.FilterProjectId is { } p && !await db.Projects.AnyAsync(x => x.Id == p)) return "That project doesn't exist.";
        if (req.FilterUserId is { } u)
        {
            if (!await db.Users.AnyAsync(x => x.Id == u)) return "That person doesn't exist.";
            if (req.Kind == ReportKind.Time && !(await TimeAccess.ForAsync(db, current)).CanSee(u))
                return "You can only report on people whose time you can see.";
        }
        if (ProjectEndpoints.Clean(req.FilterStatus) is { } s && !new[] { WoStatus.New, WoStatus.InWork, WoStatus.OnHold, WoStatus.Closed, WoStatus.Cancelled }.Contains(s)) return "That status doesn't exist.";
        return null;
    }

    public record FilterNames(string? Type, string? Line, string? Project, string? Person, string? Status)
    {
        public string Text => string.Join(" · ", new[] { Type is null ? null : $"Type {Type}", Line is null ? null : $"Line {Line}", Project is null ? null : $"Project {Project}", Person is null ? null : $"Person {Person}", Status is null ? null : $"Status {Status}" }.Where(x => x is not null));
    }

    internal static async Task<FilterNames> FilterNamesAsync(TorqdDb db, SavedReport r) => new(
        r.FilterTypeId is null ? null : await db.WorkOrderTypes.Where(x => x.Id == r.FilterTypeId).Select(x => x.Name).FirstOrDefaultAsync(),
        r.FilterLineId is null ? null : await db.ProductLines.Where(x => x.Id == r.FilterLineId).Select(x => x.Name).FirstOrDefaultAsync(),
        r.FilterProjectId is null ? null : await db.Projects.Where(x => x.Id == r.FilterProjectId).Select(x => x.Name).FirstOrDefaultAsync(),
        r.FilterUserId is null ? null : await db.Users.Where(x => x.Id == r.FilterUserId).Select(x => x.DisplayName).FirstOrDefaultAsync(),
        r.FilterStatus);

    static async Task<HashSet<Guid>?> TimeUsersAsync(TorqdDb db, CurrentUser current, string kind)
    {
        if (kind != ReportKind.Time) return null;
        return (await TimeAccess.ForAsync(db, current)).VisibleUserIdsOrNull();
    }

    internal static async Task<object> DetailAsync(TorqdDb db, SavedReport r, HashSet<Guid>? visibleUserIds = null)
    {
        var d = await ReportBuilder.BuildAsync(db, r, visibleUserIds);
        var names = await FilterNamesAsync(db, r);
        return new
        {
            r.Id, r.Kind, kindLabel = ReportKind.Label(r.Kind), r.Seq, r.Title, r.PeriodStart, r.PeriodEnd, r.PeriodLabel, r.TimeZone, r.FilterTypeId, r.FilterLineId, r.FilterProjectId, r.FilterUserId, r.FilterStatus,
            filterText = names.Text, r.Notes, sections = r.Sections.Split(',', StringSplitOptions.RemoveEmptyEntries), r.Status, r.CancelReason, r.CancelledAt, r.CancelledByName,
            r.CreatedAt, r.CreatedByName, r.UpdatedAt, r.UpdatedByName, data = d,
        };
    }

    public record ReportTable(string Name, string[] Head, List<object?[]> Rows);

    /// <summary>The ticked sections as tables: one Excel sheet each, or one block each in the CSV.</summary>
    static List<ReportTable> Tables(SavedReport r, ReportData d, FilterNames names)
    {
        var on = r.Sections.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var list = new List<ReportTable>();
        var rows = new List<object?[]>
        {
            new object?[] { "Report", $"{ReportKind.Label(r.Kind)} {r.Seq}" }, new object?[] { "Title", r.Title }, new object?[] { "Period", r.PeriodLabel },
            new object?[] { "Filters", names.Text.Length == 0 ? "None" : names.Text }, new object?[] { "Status", r.Status }, new object?[] { "Figures as of", d.AsOf },
        };
        if (r.Status == ChargebackStatus.Cancelled) rows.Add(new object?[] { "Cancelled", $"{r.CancelledByName}: {r.CancelReason}" });
        if (on.Contains("summary")) foreach (var k in d.Summary) rows.Add(new object?[] { k.Label, k.Value });
        if (on.Contains("notes") && r.Notes is not null) rows.Add(new object?[] { "Notes", r.Notes });
        list.Add(new("Report", ["Item", "Value"], rows));

        void Sheet(string key, string name, string[] head, IEnumerable<object?[]> data) { if (on.Contains(key)) list.Add(new(name, head, data.ToList())); }
        var groupHead = new[] { "Group", "Orders", "Opened", "Closed", "Cancelled", "People hours", "Crew hours", "Total hours" };
        object?[] G(GroupRow x) => [x.Label, x.Orders, x.Opened, x.Closed, x.Cancelled, x.People, x.Crew, x.Total];
        var orderHead = new[] { "Number", "Type", "Description", "Part", "Product line", "Project", "Status now", "Created", "Closed", "Closed by", "Cancelled", "People hours", "Crew hours", "Total hours" };
        object?[] O(OrderRow o) => [o.Number, o.Type, o.Title, o.Part, o.Line, o.Project, o.Status, o.CreatedAt, o.ClosedAt, o.ClosedBy, o.CancelledAt, o.People, o.Crew, o.Total];
        Sheet("bystatus", "By status", ["Status now", "Orders"], d.ByStatus.Select(x => new object?[] { x.Label, x.Count }));
        Sheet("bytype", "By type", groupHead, d.ByType.Select(G));
        Sheet("byline", "By product line", groupHead, d.ByLine.Select(G));
        Sheet("projects", "Projects", ["Project", "Status", "Orders worked", "People hours", "Crew hours", "Total hours", "Opened this month", "Closed this month"],
            d.Projects.Select(p => new object?[] { p.Name, p.Status, p.Orders, p.People, p.Crew, p.Total, p.OpenedIn, p.ClosedIn }));
        Sheet("people", "People", ["Person", "Entries", "Hours", "First", "Last"], d.People.Select(p => new object?[] { p.Person, p.Entries, p.Hours, p.First, p.Last }));
        Sheet("days", "Days", ["Day", "Weekday", "Entries", "People hours", "Crew hours", "Total hours"], d.Days.Select(x => new object?[] { DateFormats.ParseDayKey(x.Label), x.Sub, x.Entries, x.People, x.Crew, x.Total }));
        Sheet("orders", r.Kind == ReportKind.Time ? "By order" : "Work orders", r.Kind == ReportKind.Time ? ["Work order or project", "Type", "Entries", "People hours", "Crew hours", "Total hours"] : orderHead,
            r.Kind == ReportKind.Time ? d.OrderHours.Select(x => new object?[] { x.Label, x.Sub, x.Entries, x.People, x.Crew, x.Total }) : d.Orders.Select(O));
        Sheet("toporders", "Most hours", orderHead, d.TopOrders.Select(O));
        Sheet("crew", "Crew sessions", ["On", "Started", "Stopped", "Paused (min)", "Crew", "Lead", "Labor hours"], d.Crew.Select(c => new object?[] { c.On, c.Start, c.End, c.Paused, c.CrewSize, c.Lead, c.Hours }));
        Sheet("entries", "Time entries", ["Person", "On", "Start", "End", "Hours", "Source"], d.Entries.Select(e => new object?[] { e.Person, e.On, e.Start, e.End, e.Hours, e.Source }));
        Sheet("chargebacks", "Chargebacks", ["Report", "Title", "Supplier", "Hours", "Total"], d.Chargebacks.Select(c => new object?[] { $"Chargeback {c.Seq}", c.Title, c.Supplier, c.TotalHours, c.Total }));
        Sheet("forms", "Forms", ["Form", "Reference", "Status", "Submitted", "Signed off"], d.Forms.Select(f => new object?[] { f.Form, f.Reference, f.Status, f.SubmittedAt, f.SignedOffAt }));
        return list;
    }

    // ---------- Excel: one sheet per ticked section ----------
    static byte[] Excel(List<ReportTable> tables)
    {
        using var wb = new XLWorkbook();
        foreach (var t in tables) ProjectEndpoints.Table(wb.AddWorksheet(t.Name), t.Head, t.Rows);
        var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    // ---------- CSV: the same sections one after another, each under its name, dates as MM/DD/YYYY ----------
    public static string CsvCell(object? v)
    {
        var s = v switch
        {
            null => "", DateTime d => d.TimeOfDay == TimeSpan.Zero && d.Kind != DateTimeKind.Utc ? DateFormats.Day(d) : DateFormats.DateTime(d),
            decimal m => m.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), double x => x.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture),
            var o => o.ToString() ?? "",
        };
        // Leading = + - @ would run as a formula in Excel; a quote mark keeps it as text.
        if (s.Length > 0 && "=+-@".Contains(s[0]) && v is string) s = "'" + s;
        return s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
    }

    public static byte[] Csv(List<ReportTable> tables)
    {
        var sb = new System.Text.StringBuilder();
        var first = true;
        foreach (var t in tables)
        {
            if (!first) sb.Append("\r\n");
            first = false;
            sb.Append(CsvCell(t.Name)).Append("\r\n");
            sb.Append(string.Join(",", t.Head.Select(CsvCell))).Append("\r\n");
            foreach (var row in t.Rows) sb.Append(string.Join(",", row.Select(CsvCell))).Append("\r\n");
        }
        return System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    /// <summary>The report as Excel or CSV, worked out from the records now. Shared by the download, share links and schedules.</summary>
    public static async Task<(byte[] Bytes, string ContentType, string FileName)> ExportAsync(TorqdDb db, SavedReport r, string format, HashSet<Guid>? visibleUserIds = null)
    {
        var d = await ReportBuilder.BuildAsync(db, r, visibleUserIds);
        var tables = Tables(r, d, await FilterNamesAsync(db, r));
        var baseName = $"{ReportKind.Label(r.Kind)} {r.Seq} - {ProjectEndpoints.SafeName(r.Title)}";
        return format == "csv"
            ? (Csv(tables), "text/csv", baseName + ".csv")
            : (Excel(tables), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", baseName + ".xlsx");
    }
}
