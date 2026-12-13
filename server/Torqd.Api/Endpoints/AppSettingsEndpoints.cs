using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Services;

namespace Torqd.Api.Endpoints;

/// <summary>One setting on Admin · Settings. Kind is bool, int, text or choice. Every on/off setting starts off.</summary>
public record SettingDef(string Key, string Label, string Help, string Kind, object Default, int Min = 0, int Max = 0, string[]? Choices = null, int MaxLength = 200, string[]? ChoiceLabels = null);
public record SettingArea(string Key, string Label, string Help, SettingDef[] Fields);

/// <summary>
/// Sequfloh's settings pages, in the TORQ'D design. Stored one value per row in the settings table as "app.{area}.{key}".
/// A value that was never saved reads as its default; every on/off starts off, so nothing behaves differently until an Admin turns it on.
/// Numbers and text default to the values Sequfloh itself shipped with.
/// </summary>
public static class AppSettingsEndpoints
{
    public static readonly SettingArea[] Areas =
    [
        new("general", "General", "How lists and the start page behave.", [
            new("recordsPerPage", "Records per page", "Rows shown per page in long lists.", "int", 25, 10, 500),
            new("recentItemsLimit", "Recent items", "How many recently opened records are remembered.", "int", 10, 0, 50),
            new("favoritesEnabled", "Favorites", "Lets people star records to find them again.", "bool", false),
        ]),
        new("workInstructions", "Work instructions", "Rules for work instructions and procedures.", [
            new("effectiveDateRequired", "Effective date required", "A work instruction needs an effective date before it's released.", "bool", false),
            new("revisionReasonRequired", "Revision reason required", "A new revision needs a reason.", "bool", false),
            new("trainingAcknowledgementRequired", "Training acknowledgement", "People acknowledge a released work instruction before using it.", "bool", false),
            new("obsoleteRetentionYears", "Keep obsolete for (years)", "How long obsolete work instructions are kept.", "int", 10, 0, 100),
            new("printFooter", "Print footer", "Line printed at the bottom of work instructions. Blank prints none.", "text", "", MaxLength: 300),
        ]),
        new("tracking", "Tracking", "Time variance and overdue warnings on work orders.", [
            new("varianceWarningPercent", "Variance warning (%)", "Time over the estimate that shows as a warning.", "int", 10, 0, 1000),
            new("varianceCriticalPercent", "Variance critical (%)", "Time over the estimate that shows as critical.", "int", 25, 0, 1000),
            new("defaultMinimumMinutes", "Default minimum minutes", "Shortest expected time for a task.", "int", 15, 0, 10000),
            new("defaultMaximumMinutes", "Default maximum minutes", "Longest expected time for a task.", "int", 60, 0, 10000),
            new("overdueThresholdHours", "Overdue after (hours)", "Hours after the due date before a task counts as overdue.", "int", 0, 0, 10000),
            new("approachingDueHours", "Approaching due (hours)", "Hours before the due date when a task shows as coming due.", "int", 24, 0, 10000),
            new("varianceReasonRequired", "Variance reason required", "Ask for a reason when time runs over the estimate.", "bool", false),
        ]),
        new("validation", "Validation / FAI", "Evidence rules for validation and FAI work orders.", [
            new("evidenceRequired", "Validation evidence required", "A validation order needs evidence (photo or file) before it's closed.", "bool", false),
            new("faiEvidenceRequiredForFailures", "FAI evidence for failures", "A failed FAI characteristic needs evidence.", "bool", false),
        ]),
        new("notifications", "Notifications", "Messages sent inside TORQ'D.", [
            new("assignedWork", "Assigned work", "Tell people when work is assigned to them.", "bool", false),
            new("overdueWork", "Overdue work", "Tell people when their work is overdue.", "bool", false),
            new("failedRecords", "Failed records", "Tell people when a record fails.", "bool", false),
            new("releasedInstructions", "Released instructions", "Tell people when a work instruction is released.", "bool", false),
            new("supersededInstructions", "Superseded instructions", "Tell people when a work instruction is superseded.", "bool", false),
            new("approachingDueDates", "Approaching due dates", "Tell people when work is coming due.", "bool", false),
        ]),
        new("revisions", "Revision format", "How revisions are written. Revisions are always typed by people; nothing is bumped automatically.", [
            new("revisionFormat", "Revision format", "Letters (A, B, C) or two digits (00, 01, 02), as a guide when typing a revision.", "choice", "Letters", Choices: ["Letters", "TwoDigits"]),
            new("drawingApprovalRequired", "Drawing approval", "A new drawing revision waits for release before it becomes current.", "bool", false),
        ]),
        new("display", "Display", "How screens look.", [
            new("compactTables", "Compact tables", "Tighter rows in lists.", "bool", false),
            new("openFormsInNewWindow", "Open forms in a new window", "Filling out a form opens it in its own window.", "bool", false),
            new("defaultTrackingFilter", "Default work order filter", "Which work orders a list shows first.", "choice", "open", Choices: ["open", "all", "mine"]),
            new("defaultFolderView", "Default folder view", "Which files a folder shows first.", "choice", "current", Choices: ["current", "all"]),
        ]),
        new("export", "Export", "File names and headings on exported files.", [
            new("filenamePattern", "File name pattern", "{report} and {date} are filled in.", "text", "{report}-{date}", MaxLength: 120),
            new("dateFormat", "Date format", "How dates are written in exports.", "text", "yyyy-MM-dd HH:mm", MaxLength: 40),
            new("organizationHeading", "Heading", "Printed at the top of exports. Blank prints none.", "text", "", MaxLength: 200),
        ]),
        new("security", "Security", "Extra checks.", [
            new("requireReasonForOverride", "Reason for overrides", "Ask for a reason when someone overrides a rule.", "bool", false),
            new("exportsRequirePermission", "Exports need permission", "Only people with the export permission can export.", "bool", false),
        ]),
        new("dayClock", "Day clock", "When the shop day ends. Times are America/New_York.", [
            new("autoEnd", "End the day automatically", "Clocks everyone out at the end time unless they chose Working late.", "bool", false),
            new("endTime", "End time", "24-hour time, for example 16:00 for 4:00 PM.", "time", "16:00"),
            new("hardCapMinutes", "Working late up to (minutes)", "How long after the end time Working late can run before the clock closes. 240 is 8:00 PM when the day ends at 4:00 PM.", "int", 240, 0, 720),
            new("warnMinutes", "Warn before (minutes)", "Minutes before the end time when the clock offers Working late.", "int", 15, 0, 240),
        ]),
        new("more", "More settings", "Controls for features that are already in TORQ'D. Each one starts the way the app works today.", [
            new("applicationName", "Application name", "Shown in the browser tab. Blank keeps TORQ'D.", "text", ""),
            new("dateFormat", "Date format", "How dates show on screen. MM/DD/YYYY is how they show today. A person can choose their own in My settings.", "choice", "MM/DD/YYYY", Choices: MoreSettings.DateFormats),
            new("timeZone", "Default time zone", "The day clock uses this. America/New_York is today's clock. Work order numbers stay on America/New_York.", "text", "America/New_York", MaxLength: 80),
            new("allowedDomains", "Allowed work email domains", "Comma-separated, for example example.com. Blank allows any email, which is how new accounts work today.", "text", "", MaxLength: 500),
            new("landingPage", "Default landing page", "Where someone starts when they sign in fresh and haven't picked their own page. Shop Floor is today's start. Open tabs still come back the way Sign-in settings say.", "choice", "/", Choices: MoreSettings.Landings, ChoiceLabels: MoreSettings.LandingLabels),
            new("preventSelfApproval", "Author cannot approve own instruction", "The person who created or submitted a work instruction can't approve it. Off, anyone with approve permission can sign it, including the author.", "bool", false),
            new("releasedInstructionsOnly", "Approval required before a work instruction is used", "Work orders, inspection requests and repair profiles can only use a released work instruction. Off, a draft or in-review instruction can still be used.", "bool", false),
            new("approvalStatement", "Approval statement", "The meaning selected when someone approves a work instruction. Approved for release is the one selected today.", "text", "Approved for release", MaxLength: 200),
            new("technicianSignoffRequired", "Technician sign-off required", "A work order can't close until someone with sign-off permission signs it. Off, sign-off stays optional on each order.", "bool", false),
            new("pendingReview", "Pending review", "The bell tells people who can approve work instructions when one is waiting. Off, the bell doesn't add that line.", "bool", false),
        ]),
    ];

    public static string Key(string area, string key) => $"app.{area}.{key}";

    public static async Task<Dictionary<string, Dictionary<string, object>>> ReadAllAsync(TorqdDb db)
    {
        var stored = await db.Settings.AsNoTracking().Where(s => s.Key.StartsWith("app.")).ToDictionaryAsync(s => s.Key, s => s.Value);
        return Areas.ToDictionary(a => a.Key, a => a.Fields.ToDictionary(f => f.Key, f => stored.TryGetValue(Key(a.Key, f.Key), out var v) ? Parse(f, v) : f.Default));
    }

    public static async Task<Dictionary<string, object>> ReadAsync(TorqdDb db, string area) => (await ReadAllAsync(db))[area];

    static object Parse(SettingDef f, string v) => f.Kind switch
    {
        "bool" => v == "true",
        "int" => int.TryParse(v, out var i) ? i : f.Default,
        _ => v,
    };

    static string? Check(SettingDef f, JsonElement v, out string stored)
    {
        stored = "";
        switch (f.Kind)
        {
            case "bool":
                if (v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return $"{f.Label} must be on or off.";
                stored = v.GetBoolean() ? "true" : "false"; return null;
            case "int":
                if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var i)) return $"{f.Label} must be a whole number.";
                if (i < f.Min || i > f.Max) return $"{f.Label} must be from {f.Min} to {f.Max}.";
                stored = i.ToString(); return null;
            case "choice":
                var c = v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
                if (f.Choices is null || !f.Choices.Contains(c)) return $"Pick a {f.Label.ToLowerInvariant()} from the list.";
                stored = c; return null;
            case "time":
                var t = v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";
                if (!TimeOnly.TryParseExact(t, "HH:mm", out _)) return $"{f.Label} must be a time like 16:00.";
                stored = t; return null;
            default:
                var s = v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : v.ValueKind == JsonValueKind.Null ? "" : null;
                if (s is null) return $"{f.Label} must be text.";
                if (s.Length > f.MaxLength) return $"Keep {f.Label.ToLowerInvariant()} to {f.MaxLength} characters.";
                stored = s; return null;
        }
    }

    public static void MapAppSettings(this WebApplication app)
    {
        app.MapGet("/api/admin/settings", async (TorqdDb db) => new { areas = Areas, values = await ReadAllAsync(db) }).RequireAny(Permissions.SettingsManage);
        // What screens need to know (no secrets): the saved values for every area.
        app.MapGet("/api/settings", async (TorqdDb db) => await ReadAllAsync(db)).RequireAny();

        app.MapPut("/api/admin/settings/{area}", async (string area, JsonElement body, TorqdDb db, AuditTrail audit) =>
        {
            var def = Areas.FirstOrDefault(a => a.Key == area);
            if (def is null) return Results.NotFound();
            if (body.ValueKind != JsonValueKind.Object) return Validate.Problem("Send the settings as an object.");
            var keys = def.Fields.Select(f => Key(area, f.Key)).ToList();
            var rows = await db.Settings.Where(s => keys.Contains(s.Key)).ToDictionaryAsync(s => s.Key);
            var changed = new List<string>();
            foreach (var p in body.EnumerateObject())
            {
                var f = def.Fields.FirstOrDefault(x => x.Key == p.Name);
                if (f is null) continue;
                if (Check(f, p.Value, out var v) is { } bad) return Validate.Problem(bad);
                if (area == "more" && f.Key == "timeZone" && v.Length > 0 && !MoreSettings.KnownZone(v)) return Validate.Problem("Use a time zone like America/New_York.");
                var k = Key(area, f.Key);
                if (rows.TryGetValue(k, out var row)) { if (row.Value != v) { row.Value = v; changed.Add(f.Label); } }
                else { db.Settings.Add(new AppSetting { Key = k, Value = v }); if (v != Default(f)) changed.Add(f.Label); }
            }
            await db.SaveChangesAsync();
            if (changed.Count > 0) await audit.RecordAsync("setting", area, Key(area, "*"), $"Changed {def.Label} settings: {string.Join(", ", changed)}");
            return Results.Ok(await ReadAsync(db, area));
        }).RequireAny(Permissions.SettingsManage);
    }

    static string Default(SettingDef f) => f.Default switch { bool b => b ? "true" : "false", var o => o.ToString() ?? "" };
}
