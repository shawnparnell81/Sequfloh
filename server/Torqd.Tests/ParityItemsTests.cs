using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Torqd.Api.Domain;
using Torqd.Api.Reports;

namespace Torqd.Tests;

public class ScheduleMathTests
{
    [Fact]
    public void Next_run_and_previous_period_follow_the_report_time_zone()
    {
        var ny = ReportSchedules.Zone("America/New_York");
        var weekly = new ReportSchedule { Frequency = ScheduleFrequency.Weekly, DayOfWeek = 1, Hour = 7 };
        // Saturday 11/28/2026 3:00 PM New York (20:00 UTC) -> Monday 11/30/2026 7:00 AM New York (12:00 UTC)
        Assert.Equal(new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc), ReportSchedules.NextRun(weekly, ny, new DateTime(2026, 11, 28, 20, 0, 0, DateTimeKind.Utc)));
        var monthly = new ReportSchedule { Frequency = ScheduleFrequency.Monthly, DayOfMonth = 1, Hour = 6 };
        Assert.Equal(new DateTime(2026, 12, 1, 11, 0, 0, DateTimeKind.Utc), ReportSchedules.NextRun(monthly, ny, new DateTime(2026, 11, 28, 20, 0, 0, DateTimeKind.Utc)));

        var (s, e, label) = ReportSchedules.PreviousPeriod(ScheduleFrequency.Weekly, ny, new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc));
        Assert.Equal("11/23/2026 – 11/29/2026", label);
        Assert.Equal(new DateTime(2026, 11, 23, 5, 0, 0, DateTimeKind.Utc), s);
        Assert.Equal(new DateTime(2026, 11, 30, 5, 0, 0, DateTimeKind.Utc), e);
        Assert.Equal("November 2026", ReportSchedules.PreviousPeriod(ScheduleFrequency.Monthly, ny, new DateTime(2026, 12, 1, 11, 0, 0, DateTimeKind.Utc)).Label);
        Assert.Equal("11/27/2026", ReportSchedules.PreviousPeriod(ScheduleFrequency.Daily, ny, new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc)).Label);
    }

    [Fact]
    public void Csv_cells_use_mm_dd_yyyy_and_never_start_a_formula()
    {
        Assert.Equal("11/28/2026", ReportEndpoints.CsvCell(new DateTime(2026, 11, 28)));
        Assert.Equal("11/28/2026 8:05 PM", ReportEndpoints.CsvCell(new DateTime(2026, 11, 28, 20, 5, 0, DateTimeKind.Utc)));
        Assert.Equal("'=SUM(A1)", ReportEndpoints.CsvCell("=SUM(A1)"));
        Assert.Equal("\"Test, with comma\"", ReportEndpoints.CsvCell("Test, with comma"));
    }
}

[Collection("db")]
public class ParityItemsTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;
    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    static byte[] Text(string s) => Encoding.UTF8.GetBytes(s);

    async Task<HttpClient> UserWith(HttpClient admin, string email, params string[] perms)
    {
        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test " + email, permissions = perms }));
        await admin.PostAsJsonAsync("/api/users", new { displayName = "Test " + email, email, isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" });
        var c = app.Client();
        await c.PostAsJsonAsync("/api/auth/login", new { email, password = "test-password-2" });
        return c;
    }

    static async Task<Guid[]> Drawings(HttpClient c, Guid? line, params string[] numbers)
    {
        var form = new MultipartFormDataContent { { new StringContent("Released"), "status" } };
        if (line is { } l) form.Add(new StringContent(l.ToString()), "lineId");
        foreach (var n in numbers) { form.Add(new ByteArrayContent(Text(n)), "files", $"Test {n}.pdf"); form.Add(new StringContent(n), "numbers"); form.Add(new StringContent("A"), "revisions"); }
        var r = await Json(await c.PostAsync("/api/eng/drawings/import", form));
        return r.GetProperty("results").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToArray();
    }

    [Fact]
    public async Task Drawings_imported_into_a_folder_are_in_that_folder_and_counted_there()
    {
        var admin = await app.SetupAdminAsync();
        var line = (await Json(await admin.PostAsJsonAsync("/api/eng/lines", new { name = "Test Shocks", isHidden = false }))).GetProperty("id").GetGuid();
        var folder = (await Json(await admin.PostAsJsonAsync("/api/eng/drawings/folders", new { name = "Test Folder" }))).GetProperty("id").GetGuid();
        var form = new MultipartFormDataContent { { new StringContent("Released"), "status" }, { new StringContent(line.ToString()), "lineId" }, { new StringContent(folder.ToString()), "folderId" } };
        foreach (var n in new[] { "TEST-F1", "TEST-F2" }) { form.Add(new ByteArrayContent(Text(n)), "files", $"Test {n}.pdf"); form.Add(new StringContent(n), "numbers"); form.Add(new StringContent(""), "revisions"); }
        Assert.Equal(2, (await Json(await admin.PostAsync("/api/eng/drawings/import", form))).GetProperty("added").GetInt32());
        await Drawings(admin, line, "TEST-F3"); // no folder picked: not in a folder

        Assert.Equal(2, (await Json(await admin.GetAsync($"/api/eng/drawings?folderId={folder}&lineId={line}"))).GetArrayLength());
        Assert.Equal("TEST-F3", (await Json(await admin.GetAsync("/api/eng/drawings?unfiled=true"))).EnumerateArray().Single().GetProperty("drawingNumber").GetString());
        Assert.Equal(2, (await Json(await admin.GetAsync("/api/eng/drawings/folders"))).EnumerateArray().Single().GetProperty("drawings").GetInt32());
        var d = await Json(await admin.GetAsync($"/api/eng/drawings/{(await Json(await admin.GetAsync($"/api/eng/drawings?folderId={folder}")))[0].GetProperty("id").GetGuid()}"));
        Assert.Equal("", d.GetProperty("revisions")[0].GetProperty("revision").GetString()); // revision left as typed (blank)
        Assert.StartsWith("Test TEST-F", d.GetProperty("revisions")[0].GetProperty("fileName").GetString()); // file name kept

        var bad = new MultipartFormDataContent { { new StringContent("Released"), "status" }, { new StringContent(Guid.NewGuid().ToString()), "folderId" }, { new ByteArrayContent(Text("x")), "files", "Test X.pdf" }, { new StringContent("TEST-X"), "numbers" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync("/api/eng/drawings/import", bad)).StatusCode);
    }

    [Fact]
    public async Task Drawings_move_to_folders_and_delete_all_needs_its_permission_and_the_exact_count()
    {
        var admin = await app.SetupAdminAsync();
        var line = (await Json(await admin.PostAsJsonAsync("/api/eng/lines", new { name = "Test Line", isHidden = false }))).GetProperty("id").GetGuid();
        var ids = await Drawings(admin, line, "TEST-D1", "TEST-D2");
        var keep = (await Drawings(admin, null, "TEST-KEEP"))[0];
        var folder = (await Json(await admin.PostAsJsonAsync("/api/eng/drawings/folders", new { name = "Test Folder" }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/eng/drawings/folders", new { name = "test folder" })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/eng/drawings/move", new { drawingIds = new[] { keep }, folderId = folder })).StatusCode);
        var inFolder = await Json(await admin.GetAsync($"/api/eng/drawings?folderId={folder}"));
        Assert.Equal("TEST-KEEP", inFolder.EnumerateArray().Single().GetProperty("drawingNumber").GetString());
        var kept = await Json(await admin.GetAsync($"/api/eng/drawings/{keep}"));
        Assert.Equal("Test Folder", kept.GetProperty("folderName").GetString());
        Assert.Equal("Test TEST-KEEP.pdf", kept.GetProperty("revisions")[0].GetProperty("fileName").GetString());
        Assert.Equal("A", kept.GetProperty("revisions")[0].GetProperty("revision").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/eng/drawings/folders/{folder}")).StatusCode);

        var deleter = await UserWith(admin, "del@example.test", "engineering.view", "drawings.delete");
        Assert.Equal(HttpStatusCode.Forbidden, (await deleter.PostAsJsonAsync("/api/eng/drawings/delete-all", new { lineId = line, confirm = "2" })).StatusCode);
        var preview = await Json(await admin.PostAsJsonAsync("/api/eng/drawings/delete-all/preview", new { lineId = line }));
        Assert.Equal(2, preview.GetProperty("drawings").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/eng/drawings/delete-all", new { lineId = line, confirm = "yes" })).StatusCode);
        Assert.Equal(2, (await Json(await admin.PostAsJsonAsync("/api/eng/drawings/delete-all", new { lineId = line, confirm = "2" }))).GetProperty("deleted").GetInt32());
        var left = await Json(await admin.GetAsync("/api/eng/drawings"));
        Assert.Equal("TEST-KEEP", left.EnumerateArray().Single().GetProperty("drawingNumber").GetString());
    }

    [Fact]
    public async Task Archived_files_leave_the_explorer_and_search_and_close_their_share_links()
    {
        var admin = await app.SetupAdminAsync();
        var form = new MultipartFormDataContent { { new ByteArrayContent(Text("hello")), "files", "Test Shared Notes.txt" } };
        var file = (await Json(await admin.PostAsync("/api/files/upload", form))).GetProperty("results")[0].GetProperty("fileId").GetGuid();

        var made = await Json(await admin.PostAsJsonAsync("/api/shares", new { kind = "file", targetId = file, days = 3, signedInOnly = false }));
        var token = made.GetProperty("link").GetString()!.Split("/share/")[1];
        var anon = app.Client();
        Assert.Equal("Test Shared Notes.txt", (await Json(await anon.GetAsync($"/api/share/{token}"))).GetProperty("file").GetProperty("name").GetString());
        Assert.Equal("hello", await (await anon.GetAsync($"/api/share/{token}/download")).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/shares", new { kind = "file", targetId = file, days = 31, signedInOnly = false })).StatusCode);

        var inside = await Json(await admin.PostAsJsonAsync("/api/shares", new { kind = "file", targetId = file, days = 1, signedInOnly = true }));
        var insideToken = inside.GetProperty("link").GetString()!.Split("/share/")[1];
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync($"/api/share/{insideToken}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/share/{insideToken}")).StatusCode);

        var noShare = await UserWith(admin, "noshare@example.test", "files.view");
        Assert.Equal(HttpStatusCode.Forbidden, (await noShare.PostAsJsonAsync("/api/shares", new { kind = "file", targetId = file, days = 1, signedInOnly = false })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noShare.PostAsync($"/api/files/{file}/archive", null)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/files/{file}/archive", null)).StatusCode);
        var browse = await Json(await admin.GetAsync("/api/files/browse"));
        Assert.Equal(0, browse.GetProperty("files").GetArrayLength());
        Assert.Equal(1, browse.GetProperty("archivedHere").GetInt32());
        Assert.Equal(1, (await Json(await admin.GetAsync("/api/files/browse?archived=true"))).GetProperty("files").GetArrayLength());
        Assert.DoesNotContain((await Json(await admin.GetAsync("/api/search?q=Test Shared Notes"))).EnumerateArray(), h => h.GetProperty("kind").GetString() == "file");
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync($"/api/share/{token}")).StatusCode);
        var again = await admin.PostAsync("/api/files/upload", new MultipartFormDataContent { { new ByteArrayContent(Text("x")), "files", "Test Shared Notes.txt" } });
        Assert.Contains("archived", (await Json(again)).GetProperty("results")[0].GetProperty("message").GetString());

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/files/{file}/restore", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync($"/api/share/{token}")).StatusCode);
        Assert.Equal(2, (await Json(await admin.GetAsync($"/api/shares?kind=file&targetId={file}"))).GetArrayLength());
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/shares/{made.GetProperty("share").GetProperty("id").GetGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync($"/api/share/{token}/download")).StatusCode);
    }

    [Fact]
    public async Task Reports_export_csv_share_read_only_and_run_on_a_schedule_without_email()
    {
        var admin = await app.SetupAdminAsync();
        var start = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var id = (await Json(await admin.PostAsJsonAsync("/api/reports", new { kind = "monthly", title = "Test monthly", periodStart = start, periodEnd = start.AddMonths(1), periodLabel = "November 2026", timeZone = "UTC", notes = "Test notes" }))).GetProperty("id").GetGuid();

        var csv = await admin.GetAsync($"/api/reports/{id}/export?format=csv");
        Assert.Equal("text/csv", csv.Content.Headers.ContentType!.MediaType);
        var text = await csv.Content.ReadAsStringAsync();
        Assert.Contains("Report\r\nItem,Value\r\n", text);
        Assert.Contains("Title,Test monthly", text);
        Assert.Matches(@"Figures as of,\d{2}/\d{2}/\d{4} ", text);

        var share = await Json(await admin.PostAsJsonAsync("/api/shares", new { kind = "report", targetId = id, days = 7, signedInOnly = false }));
        var token = share.GetProperty("link").GetString()!.Split("/share/")[1];
        var anon = app.Client();
        var opened = await Json(await anon.GetAsync($"/api/share/{token}"));
        Assert.Equal("Test monthly", opened.GetProperty("report").GetProperty("title").GetString());
        Assert.Contains("Title,Test monthly", await (await anon.GetAsync($"/api/share/{token}/download?format=csv")).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync($"/api/reports/{id}")).StatusCode);

        var viewer = await UserWith(admin, "rv@example.test", "reports.view");
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PutAsJsonAsync($"/api/reports/{id}/schedule", new { frequency = "weekly", dayOfWeek = 1, hour = 7, period = "previous", format = "csv", recipients = Array.Empty<Guid>(), isActive = true })).StatusCode);
        var me = await Json(await admin.GetAsync("/api/me"));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/reports/{id}/schedule", new { frequency = "monthly", dayOfMonth = 31, hour = 7, period = "previous", format = "csv", isActive = true })).StatusCode);
        var saved = await Json(await admin.PutAsJsonAsync($"/api/reports/{id}/schedule", new { frequency = "monthly", dayOfMonth = 1, hour = 7, period = "previous", format = "csv", recipients = new[] { me.GetProperty("id").GetGuid() }, isActive = true }));
        Assert.Equal("Monthly on day 1 at 7:00 AM", saved.GetProperty("text").GetString());
        var run = await Json(await admin.PostAsync($"/api/reports/{id}/schedule/run-now", null));
        Assert.Equal("Saved here. Email isn't set up, so nothing was sent.", run.GetProperty("result").GetString());
        var sched = await Json(await admin.GetAsync($"/api/reports/{id}/schedule"));
        Assert.False(sched.GetProperty("emailConfigured").GetBoolean());
        var runId = sched.GetProperty("runs")[0].GetProperty("id").GetGuid();
        Assert.Contains("Item,Value", await (await viewer.GetAsync($"/api/reports/runs/{runId}/download")).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Invites_give_a_one_time_link_when_no_email_is_set_up()
    {
        var admin = await app.SetupAdminAsync();
        var role = (await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test Floor", permissions = new[] { "wo.view" } }))).GetProperty("id").GetGuid();
        var made = await Json(await admin.PostAsJsonAsync("/api/users/invites", new { displayName = "Test Invitee", email = "Test.Invitee@example.test", roleIds = new[] { role } }));
        Assert.False(made.GetProperty("emailed").GetBoolean());
        Assert.False(made.GetProperty("emailConfigured").GetBoolean());
        var token = made.GetProperty("link").GetString()!.Split("/invite/")[1];

        var guest = app.Client();
        Assert.Equal("test.invitee@example.test", (await Json(await guest.GetAsync($"/api/invites/{token}"))).GetProperty("email").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.PostAsJsonAsync($"/api/invites/{token}/accept", new { password = "short" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await guest.PostAsJsonAsync($"/api/invites/{token}/accept", new { password = "test-password-3" })).StatusCode);
        var me = await Json(await guest.GetAsync("/api/me"));
        Assert.Equal("Test Invitee", me.GetProperty("displayName").GetString());
        Assert.Contains("wo.view", me.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()));
        Assert.Equal(HttpStatusCode.NotFound, (await app.Client().GetAsync($"/api/invites/{token}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/users/invites", new { displayName = "Test Again", email = "test.invitee@example.test" })).StatusCode);

        var second = await Json(await admin.PostAsJsonAsync("/api/users/invites", new { displayName = "Test Second", email = "test.second@example.test" }));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/users/invites/{second.GetProperty("invite").GetProperty("id").GetGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.Client().GetAsync($"/api/invites/{second.GetProperty("link").GetString()!.Split("/invite/")[1]}")).StatusCode);
        var floor = await UserWith(admin, "floor@example.test", "wo.view");
        Assert.Equal(HttpStatusCode.Forbidden, (await floor.PostAsJsonAsync("/api/users/invites", new { displayName = "Test X", email = "x@example.test" })).StatusCode);
    }
}
