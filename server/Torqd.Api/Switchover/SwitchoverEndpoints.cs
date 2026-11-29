using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Files;
using Torqd.Api.Services;

namespace Torqd.Api.Switchover;

/// <summary>One readiness check. State: "ok", "todo" (needs Shawn or a setting) or "warn" (fix before switch-over).</summary>
public record ReadyCheck(string Key, string Group, string Label, string State, string Detail);
public record RecordCount(string Label, int Count);

/// <summary>
/// Switch-over readiness, read-only. It never shows a secret or a connection string, only whether a setting is present,
/// and it never connects to QualGuard IQ, Sequfloh or Render.
/// </summary>
public static class SwitchoverEndpoints
{
    public const string TestDomain = "@example.test";

    public static void MapSwitchover(this WebApplication app)
    {
        app.MapGet("/api/admin/switchover", async (TorqdDb db, IWebHostEnvironment env, IOptions<StorageOptions> storage,
            IOptions<DocumentServerOptions> docs, IOptions<AssistantOptions> ask, IEmailSender email) =>
        {
            var pending = (await db.Database.GetPendingMigrationsAsync()).Count();
            var applied = (await db.Database.GetAppliedMigrationsAsync()).Count();
            var testUsers = await db.Users.CountAsync(u => u.IsActive && u.Email.EndsWith(TestDomain));
            var admins = await db.Users.Where(u => u.IsActive && !u.Email.EndsWith(TestDomain))
                .CountAsync(u => u.Roles.Any(ur => db.RolePermissions.Any(rp => rp.RoleId == ur.RoleId && rp.Permission == Permissions.RolesManage)));
            var counts = new List<RecordCount>
            {
                new("Users", await db.Users.CountAsync()), new("Product lines", await db.ProductLines.CountAsync()),
                new("Parts", await db.Parts.CountAsync()), new("Drawings", await db.Drawings.CountAsync()),
                new("Drawing revisions", await db.DrawingRevisions.CountAsync()), new("Part–drawing links", await db.PartDrawingLinks.CountAsync()),
                new("Work instructions", await db.WorkInstructions.CountAsync()), new("Folders", await db.Folders.CountAsync()),
                new("Files", await db.Files.CountAsync()), new("Blank forms", await db.FormTemplates.CountAsync()),
                new("Filled forms", await db.FilledForms.CountAsync()), new("Work orders", await db.WorkOrders.CountAsync()),
                new("Time entries", await db.TimeEntries.CountAsync()), new("Projects", await db.Projects.CountAsync()),
                new("Chargebacks", await db.Chargebacks.CountAsync()), new("Saved reports", await db.SavedReports.CountAsync()),
            };
            return Results.Ok(new { checks = Checks(env.EnvironmentName, pending, applied, storage.Value, docs.Value, ask.Value, testUsers, admins, email.Configured), counts });
        }).RequireAny(Permissions.SettingsManage);
    }

    /// <summary>The checks themselves, kept pure so they can be tested.</summary>
    public static List<ReadyCheck> Checks(string environment, int pendingMigrations, int appliedMigrations, StorageOptions storage,
        DocumentServerOptions docs, AssistantOptions ask, int activeTestUsers, int realAdmins, bool emailConfigured = false)
    {
        static bool Set(string s) => !string.IsNullOrWhiteSpace(s);
        var s3 = storage.Provider.Equals("S3", StringComparison.OrdinalIgnoreCase);
        var s3Set = Set(storage.ServiceUrl) && Set(storage.Bucket) && Set(storage.AccessKeyId) && Set(storage.SecretAccessKey);
        return
        [
            new("env", "App", "Running mode", environment == "Production" ? "ok" : "warn",
                environment == "Production" ? "Production." : $"{environment}. The live service runs as Production."),
            new("db", "App", "Database schema", pendingMigrations == 0 ? "ok" : "warn",
                pendingMigrations == 0 ? $"Up to date ({appliedMigrations} migrations)." : $"{pendingMigrations} migrations still to apply. They apply on start."),
            new("storage", "App", "File storage", s3 && s3Set ? "ok" : s3 ? "todo" : "warn",
                s3 && s3Set ? "Cloudflare R2 (S3) settings are present." : s3 ? "S3 is chosen but the R2 address, bucket or keys aren't set."
                : "Files are on this server's disk. The live service needs R2 so files survive restarts."),
            new("appurl", "App", "Public address", Set(docs.AppUrl) ? "ok" : "todo",
                Set(docs.AppUrl) ? "Set." : "DocumentServer__AppUrl isn't set yet (the address people open, e.g. on qms-guard.com)."),
            new("docs", "Optional", "ONLYOFFICE document server", docs.Configured ? "ok" : "todo",
                docs.Configured ? "Connected settings are present." : "Waits for the Oracle Always Free server. Until then forms open as previews with Download and Upload."),
            new("email", "Optional", "Email (SMTP)", emailConfigured ? "ok" : "todo",
                emailConfigured ? "Set: invites and scheduled reports are emailed." : "Not set. Invites give a link to copy, and scheduled reports are kept on the report to download. Any SMTP server works, e.g. a free Gmail app password."),
            new("ask", "Optional", "Ask assistant", ask.Enabled ? "ok" : "todo",
                ask.Enabled ? $"Key present, {ask.DailyLimit} questions a day." : "Off until a free assistant key is added."),
            new("testusers", "People", "Test accounts", activeTestUsers == 0 ? "ok" : "warn",
                activeTestUsers == 0 ? "No active test accounts." : $"{activeTestUsers} active test accounts ({TestDomain}). They must not exist on the live service."),
            new("admins", "People", "Real Admin account", realAdmins > 0 ? "ok" : "todo",
                realAdmins > 0 ? $"{realAdmins} active people can manage roles." : "No real person can manage roles yet. Shawn's account is made on the live service at setup."),
        ];
    }
}
