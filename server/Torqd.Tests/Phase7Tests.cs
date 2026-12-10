using Torqd.Api.Messages;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Torqd.Api.Projects;
using Torqd.Api.Reports;

namespace Torqd.Tests;

public class ReportDaysTests
{
    [Fact]
    public void Days_split_entries_at_local_midnight_and_crew_counts_on_its_start_day()
    {
        var ny = ReportBuilder.Zone("America/New_York");
        var u = Guid.NewGuid();
        // 10 PM to 2 AM New York time (03:00 to 07:00 UTC): 2 h on each day.
        var t = new TimeRow(Guid.NewGuid(), u, "Test A", null, null, new DateTime(2026, 11, 3, 3, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 3, 7, 0, 0, DateTimeKind.Utc), DateTime.UtcNow, "manual");
        var c = new CrewRow(Guid.NewGuid(), null, null, new DateTime(2026, 11, 3, 4, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 3, 6, 0, 0, DateTimeKind.Utc), 0, 2, null, null);
        var days = ReportBuilder.Days([t], [c], ny, DateTime.MinValue, DateTime.MaxValue);
        Assert.Equal(2, days.Count);
        Assert.Equal("2026-11-02", days[0].Label);
        Assert.Equal(2m, days[0].People);
        Assert.Equal(4m, days[0].Crew); // starts 11 PM on the 2nd
        Assert.Equal(1, days[0].Entries);
        Assert.Equal("2026-11-03", days[1].Label);
        Assert.Equal(2m, days[1].People);
        Assert.Equal(0, days[1].Entries); // the same entry, continued
    }
}

[Collection("db")]
public class Phase7Tests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;
    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    async Task<(Guid id, HttpClient c)> Person(HttpClient admin, string name, string email, string[] perms)
    {
        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = $"{name} role", permissions = perms }));
        var u = await Json(await admin.PostAsJsonAsync("/api/users", new { displayName = name, email, isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" }));
        var c = app.Client();
        (await c.PostAsJsonAsync("/api/auth/login", new { email, password = "test-password-2" })).EnsureSuccessStatusCode();
        return (u.GetProperty("id").GetGuid(), c);
    }

    static async Task<HttpResponseMessage> Send(HttpClient c, Guid conv, string body, params (string name, string text)[] files)
    {
        var form = new MultipartFormDataContent { { new StringContent(body), "body" } };
        foreach (var (name, text) in files)
        {
            var f = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(text));
            f.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
            form.Add(f, "file", name);
        }
        return await c.PostAsync($"/api/messages/conversations/{conv}/messages", form);
    }

    [Fact]
    public async Task Direct_messages_files_unread_reactions_and_access()
    {
        var admin = await app.SetupAdminAsync();
        var (aId, a) = await Person(admin, "Test Ann", "ann@example.test", ["messages.use"]);
        var (bId, b) = await Person(admin, "Test Bob", "bob@example.test", ["messages.use"]);
        var (cId, c) = await Person(admin, "Test Cal", "cal@example.test", ["wo.view"]);

        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/messages/conversations")).StatusCode);
        Assert.Equal(0, (await Json(await c.GetAsync("/api/messages/unread"))).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await a.PostAsJsonAsync("/api/messages/direct", new { userId = cId })).StatusCode); // Cal can't use messages
        var people = await Json(await a.GetAsync("/api/messages/people"));
        Assert.DoesNotContain(people.EnumerateArray(), p => p.GetProperty("displayName").GetString() == "Test Cal");

        var conv = (await Json(await a.PostAsJsonAsync("/api/messages/direct", new { userId = bId }))).GetProperty("id").GetGuid();
        Assert.Equal(conv, (await Json(await b.PostAsJsonAsync("/api/messages/direct", new { userId = aId }))).GetProperty("id").GetGuid()); // one conversation per pair

        Assert.Equal(HttpStatusCode.Created, (await Send(b, conv, "Test hello 👋", ("Test Note.txt", "version one"))).StatusCode);
        Assert.Equal(1, (await Json(await a.GetAsync("/api/messages/unread"))).GetProperty("total").GetInt32());
        Assert.Equal(0, (await Json(await b.GetAsync("/api/messages/unread"))).GetProperty("total").GetInt32()); // your own messages aren't unread
        var list = await Json(await a.GetAsync("/api/messages/conversations"));
        Assert.Equal("Test Bob", list[0].GetProperty("name").GetString());
        Assert.Equal(1, list[0].GetProperty("unread").GetInt32());
        (await a.PostAsync($"/api/messages/conversations/{conv}/read", null)).EnsureSuccessStatusCode();
        Assert.Equal(0, (await Json(await a.GetAsync("/api/messages/unread"))).GetProperty("total").GetInt32());

        // Same file name again: same file, new version; each message keeps its own version.
        (await Send(a, conv, "", ("Test Note.txt", "version two"))).EnsureSuccessStatusCode();
        var msgs = (await Json(await a.GetAsync($"/api/messages/conversations/{conv}/messages"))).GetProperty("messages");
        Assert.Equal(2, msgs.GetArrayLength());
        var att1 = msgs[0].GetProperty("attachments")[0]; var att2 = msgs[1].GetProperty("attachments")[0];
        Assert.Equal("Test Note.txt", att2.GetProperty("name").GetString());
        Assert.Equal(att1.GetProperty("fileId").GetGuid(), att2.GetProperty("fileId").GetGuid());
        Assert.Equal(2, att2.GetProperty("version").GetInt32());
        var dl = await b.GetAsync($"/api/messages/attachments/{att1.GetProperty("id").GetGuid()}/content");
        Assert.Equal("version one", await dl.Content.ReadAsStringAsync());
        Assert.Equal("Test Note.txt", dl.Content.Headers.ContentDisposition?.FileNameStar ?? dl.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.Equal("version two", await (await b.GetAsync($"/api/messages/attachments/{att2.GetProperty("id").GetGuid()}/content")).Content.ReadAsStringAsync());
        // Files from messages don't show up in the File Explorer.
        Assert.DoesNotContain("Test Note.txt", await (await admin.GetAsync("/api/search?q=Test%20Note")).Content.ReadAsStringAsync());

        // Not a member: can't see the conversation, its messages or its files, even as Admin.
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/messages/conversations/{conv}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/messages/conversations/{conv}/messages")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/messages/attachments/{att1.GetProperty("id").GetGuid()}/content")).StatusCode);

        var first = msgs[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Forbidden, (await a.PutAsJsonAsync($"/api/messages/{first}", new { body = "Test changed" })).StatusCode);
        (await b.PutAsJsonAsync($"/api/messages/{first}", new { body = "Test hello, edited" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync($"/api/messages/{first}/reactions", new { emoji = "ok" })).StatusCode);
        (await a.PostAsJsonAsync($"/api/messages/{first}/reactions", new { emoji = "👍" })).EnsureSuccessStatusCode();
        msgs = (await Json(await b.GetAsync($"/api/messages/conversations/{conv}/messages"))).GetProperty("messages");
        Assert.Equal("Test hello, edited", msgs[0].GetProperty("body").GetString());
        Assert.True(msgs[0].GetProperty("editedAt").ValueKind != JsonValueKind.Null);
        Assert.Equal("👍", msgs[0].GetProperty("reactions")[0].GetProperty("emoji").GetString());

        // Saving into Files needs the upload permission; then it keeps the exact name.
        Assert.Equal(HttpStatusCode.Forbidden, (await b.PostAsJsonAsync($"/api/messages/attachments/{att2.GetProperty("id").GetGuid()}/save-to-files", new { folderId = (Guid?)null })).StatusCode);

        // Deleting a message: Ann can't delete Bob's; Bob can. The file stays while another message uses it.
        Assert.Equal(HttpStatusCode.Forbidden, (await a.DeleteAsync($"/api/messages/{first}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await b.DeleteAsync($"/api/messages/{first}")).StatusCode);
        msgs = (await Json(await a.GetAsync($"/api/messages/conversations/{conv}/messages"))).GetProperty("messages");
        Assert.True(msgs[0].GetProperty("deleted").GetBoolean());
        Assert.Equal(0, msgs[0].GetProperty("attachments").GetArrayLength());
        Assert.Equal("version two", await (await a.GetAsync($"/api/messages/attachments/{att2.GetProperty("id").GetGuid()}/content")).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Groups_need_their_permission_and_members_can_leave()
    {
        var admin = await app.SetupAdminAsync();
        var (aId, a) = await Person(admin, "Test Ann", "ann@example.test", ["messages.use"]);
        var (bId, b) = await Person(admin, "Test Bob", "bob@example.test", ["messages.use"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await a.PostAsJsonAsync("/api/messages/groups", new { name = "Test Crew", memberIds = new[] { bId } })).StatusCode);
        var g = (await Json(await admin.PostAsJsonAsync("/api/messages/groups", new { name = "Test Crew", memberIds = new[] { aId, bId } }))).GetProperty("id").GetGuid();
        var detail = await Json(await a.GetAsync($"/api/messages/conversations/{g}"));
        Assert.Equal(3, detail.GetProperty("members").GetArrayLength());
        Assert.False(detail.GetProperty("canManage").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await a.DeleteAsync($"/api/messages/conversations/{g}/members/{bId}")).StatusCode);
        (await Send(admin, g, "Test shift note")).EnsureSuccessStatusCode();
        Assert.Equal(1, (await Json(await b.GetAsync("/api/messages/unread"))).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NoContent, (await b.DeleteAsync($"/api/messages/conversations/{g}/members/{bId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/messages/conversations/{g}")).StatusCode);
        Assert.Equal(0, (await Json(await b.GetAsync("/api/messages/unread"))).GetProperty("total").GetInt32());
        var msgs = (await Json(await a.GetAsync($"/api/messages/conversations/{g}/messages"))).GetProperty("messages");
        Assert.Contains(msgs.EnumerateArray(), m => m.GetProperty("kind").GetString() == "system" && m.GetProperty("body").GetString() == "Test Bob left.");

        // Admin (files.upload) saves a group file into Files under its exact name; a second save says it's already there.
        (await Send(admin, g, "Test drawing list", ("TEST-LIST Rev A.txt", "list"))).EnsureSuccessStatusCode();
        msgs = (await Json(await admin.GetAsync($"/api/messages/conversations/{g}/messages"))).GetProperty("messages");
        var att = msgs[msgs.GetArrayLength() - 1].GetProperty("attachments")[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/messages/attachments/{att}/save-to-files", new { folderId = (Guid?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/messages/attachments/{att}/save-to-files", new { folderId = (Guid?)null })).StatusCode);
        Assert.Contains("TEST-LIST Rev A.txt", await (await admin.GetAsync("/api/search?q=TEST-LIST")).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Time_work_order_and_monthly_reports_total_from_the_records()
    {
        var admin = await app.SetupAdminAsync();
        var type = (await Json(await admin.PostAsJsonAsync("/api/wo-types", new { name = "Test Repair", prefix = "TR", kind = "standard", color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();
        async Task<Guid> Order(string title) => (await Json(await admin.PostAsJsonAsync("/api/wo", new { typeId = type, title, partId = (Guid?)null, customer = (string?)null, quantity = (int?)null, notes = (string?)null,
            signOffRequired = false, workInstructionId = (Guid?)null, validationFormId = (Guid?)null, parts = (object?)null }))).GetProperty("id").GetGuid();
        var w1 = await Order("Test order one"); var w2 = await Order("Test order two");
        var now = DateTime.UtcNow;
        var start = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc); var end = start.AddMonths(1);
        var t0 = now.AddDays(-1) < start ? start.AddHours(1) : now.AddDays(-1);
        (await admin.PostAsJsonAsync("/api/time/entries", new { workOrderId = w1, activity = (string?)null, startedAt = t0, endedAt = t0.AddHours(2), note = (string?)null, userId = (Guid?)null })).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync("/api/crew-sessions", new { workOrderId = w2, projectId = (Guid?)null, startedAt = t0, endedAt = t0.AddHours(1), pausedMinutes = 0, crewSize = 3, lead = "Test Lead", note = (string?)null })).EnsureSuccessStatusCode();

        object Body(string kind, string title, string[]? sections = null, Guid? typeId = null) => new { kind, title, periodStart = start, periodEnd = end, periodLabel = "Test month", timeZone = "UTC",
            filterTypeId = typeId, filterLineId = (Guid?)null, filterProjectId = (Guid?)null, filterUserId = (Guid?)null, filterStatus = (string?)null, notes = "Test notes", sections };
        var time = (await Json(await admin.PostAsJsonAsync("/api/reports", Body("time", "Test time report")))).GetProperty("id").GetGuid();
        var td = await Json(await admin.GetAsync($"/api/reports/{time}"));
        Assert.Equal("Time report", td.GetProperty("kindLabel").GetString());
        Assert.Equal(1, td.GetProperty("seq").GetInt32());
        var summary = td.GetProperty("data").GetProperty("summary").EnumerateArray().ToDictionary(k => k.GetProperty("label").GetString()!, k => k.GetProperty("value"));
        Assert.Equal(2m, summary["Registered people hours"].GetDecimal());
        Assert.Equal(3m, summary["Crew and day-worker hours"].GetDecimal());
        Assert.Equal(5m, summary["Total hours"].GetDecimal());
        Assert.DoesNotContain("entries", td.GetProperty("sections").EnumerateArray().Select(s => s.GetString())); // off by default

        var wo = (await Json(await admin.PostAsJsonAsync("/api/reports", Body("wo", "Test WO report")))).GetProperty("id").GetGuid();
        var wd = await Json(await admin.GetAsync($"/api/reports/{wo}"));
        Assert.Equal(2, wd.GetProperty("data").GetProperty("orders").GetArrayLength());
        Assert.Equal(1, wd.GetProperty("seq").GetInt32()); // numbered per kind

        var monthly = (await Json(await admin.PostAsJsonAsync("/api/reports", Body("monthly", "Test monthly", typeId: type)))).GetProperty("id").GetGuid();
        var md = await Json(await admin.GetAsync($"/api/reports/{monthly}"));
        Assert.Equal(JsonValueKind.Null, md.GetProperty("filterTypeId").ValueKind); // monthly reports cover the whole shop
        var ms = md.GetProperty("data").GetProperty("summary").EnumerateArray().ToDictionary(k => k.GetProperty("label").GetString()!, k => k.GetProperty("value"));
        Assert.Equal(2, ms["Work orders opened"].GetInt32());
        Assert.Equal(5m, ms["Total hours"].GetDecimal());

        // Export: only ticked sections become sheets.
        (await admin.PutAsJsonAsync($"/api/reports/{time}", Body("time", "Test time report", ["summary", "entries"]))).EnsureSuccessStatusCode();
        var x = await admin.GetAsync($"/api/reports/{time}/export");
        Assert.Equal("Time report 1 - Test time report.xlsx", x.Content.Headers.ContentDisposition?.FileNameStar ?? x.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        using (var wb = new XLWorkbook(await x.Content.ReadAsStreamAsync()))
            Assert.Equal(new[] { "Report", "Time entries" }, wb.Worksheets.Select(s => s.Name).ToArray());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/reports/{time}", Body("wo", "Test"))).StatusCode);

        // Cancel, reopen, delete with its own permission.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/reports/{wo}/cancel", new { reason = "" })).StatusCode);
        (await admin.PostAsJsonAsync($"/api/reports/{wo}/cancel", new { reason = "Test wrong period" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/reports/{wo}", Body("wo", "Test WO report"))).StatusCode);
        (await admin.PostAsync($"/api/reports/{wo}/reopen", null)).EnsureSuccessStatusCode();
        var (_, viewer) = await Person(admin, "Test Viewer", "viewer@example.test", ["reports.view", "reports.edit"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.DeleteAsync($"/api/reports/{wo}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/reports/{wo}")).StatusCode);
    }

    [Fact]
    public async Task Mentions_ring_the_bell_pins_and_typing()
    {
        var admin = await app.SetupAdminAsync();
        var (aId, a) = await Person(admin, "Test Ann", "ann@example.test", ["messages.use"]);
        var (bId, b) = await Person(admin, "Test Bob", "bob@example.test", ["messages.use"]);
        var conv = (await Json(await a.PostAsJsonAsync("/api/messages/direct", new { userId = bId }))).GetProperty("id").GetGuid();

        async Task<string[]> Bell(HttpClient c) => (await Json(await c.GetAsync("/api/notifications"))).GetProperty("items").EnumerateArray()
            .Where(n => n.GetProperty("kind").GetString() == "mention").Select(n => n.GetProperty("title").GetString()!).ToArray();

        (await Send(a, conv, "Morning all")).EnsureSuccessStatusCode();
        Assert.Empty(await Bell(b));
        var mid = (await Json(await Send(a, conv, "@Test Bob can you check WO-1?"))).GetProperty("id").GetGuid();
        Assert.Equal(["Test Ann mentioned you"], await Bell(b));
        Assert.Empty(await Bell(a));
        (await b.PostAsync($"/api/messages/conversations/{conv}/read", null)).EnsureSuccessStatusCode();
        Assert.Empty(await Bell(b));

        // Typing shows to the other member only, and stops once they send.
        Assert.Equal(HttpStatusCode.NoContent, (await b.PostAsync($"/api/messages/conversations/{conv}/typing", null)).StatusCode);
        Assert.Equal(["Test Bob"], (await Json(await a.GetAsync($"/api/messages/conversations/{conv}/messages"))).GetProperty("typing").EnumerateArray().Select(x => x.GetString()!).ToArray());
        Assert.Empty((await Json(await b.GetAsync($"/api/messages/conversations/{conv}/messages"))).GetProperty("typing").EnumerateArray());
        (await Send(b, conv, "On it")).EnsureSuccessStatusCode();
        Assert.Empty((await Json(await a.GetAsync($"/api/messages/conversations/{conv}/messages"))).GetProperty("typing").EnumerateArray());

        // Either member can pin; outsiders can't.
        var (_, c) = await Person(admin, "Test Cal", "cal@example.test", ["messages.use"]);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsync($"/api/messages/{mid}/pin", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsync($"/api/messages/conversations/{conv}/typing", null)).StatusCode);
        Assert.True((await Json(await b.PostAsync($"/api/messages/{mid}/pin", null))).GetProperty("pinned").GetBoolean());
        var pinned = (await Json(await a.GetAsync($"/api/messages/conversations/{conv}"))).GetProperty("pinned").EnumerateArray().Single();
        Assert.Equal("Test Bob", pinned.GetProperty("pinnedByName").GetString());
        Assert.Equal("Test Ann", pinned.GetProperty("senderName").GetString());
        // Deleting the message unpins it.
        (await a.DeleteAsync($"/api/messages/{mid}")).EnsureSuccessStatusCode();
        Assert.Empty((await Json(await a.GetAsync($"/api/messages/conversations/{conv}"))).GetProperty("pinned").EnumerateArray());
        Assert.Equal(HttpStatusCode.Conflict, (await a.PostAsync($"/api/messages/{mid}/pin", null)).StatusCode);
    }

    [Fact]
    public async Task Work_order_chat_and_product_line_channels()
    {
        var admin = await app.SetupAdminAsync();
        var (aId, a) = await Person(admin, "Test Ann", "ann@example.test", ["messages.use", "wo.view"]);
        var (bId, b) = await Person(admin, "Test Bob", "bob@example.test", ["messages.use", "wo.view"]);
        var (_, c) = await Person(admin, "Test Cal", "cal@example.test", ["messages.use"]);
        var type = (await Json(await admin.PostAsJsonAsync("/api/wo-types", new { name = "Test Std", prefix = "TS", kind = "standard", color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();
        var wo = await Json(await admin.PostAsJsonAsync("/api/wo", new { typeId = type, title = "Test chat order", quantity = 1, signOffRequired = false }));
        var woId = wo.GetProperty("id").GetGuid();

        // One chat per order, named after it; opening it joins you. People without work order access can't.
        var chat = (await Json(await a.PostAsync($"/api/messages/wo/{woId}", null))).GetProperty("id").GetGuid();
        Assert.Equal(chat, (await Json(await a.PostAsync($"/api/messages/wo/{woId}", null))).GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsync($"/api/messages/wo/{woId}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.PostAsync($"/api/messages/wo/{Guid.NewGuid()}", null)).StatusCode);
        var detail = await Json(await a.GetAsync($"/api/messages/conversations/{chat}"));
        Assert.Equal("wo", detail.GetProperty("kind").GetString());
        Assert.Equal(woId, detail.GetProperty("workOrderId").GetGuid());
        Assert.Equal(wo.GetProperty("number").GetString(), detail.GetProperty("name").GetString());

        // @naming someone brings them in and rings their bell; Cal can't see work orders, so naming him does nothing.
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/messages/conversations/{chat}")).StatusCode);
        (await Send(a, chat, "@Test Bob and @Test Cal please look")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await b.GetAsync($"/api/messages/conversations/{chat}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/messages/conversations/{chat}")).StatusCode);
        var bell = (await Json(await b.GetAsync("/api/notifications"))).GetProperty("items").EnumerateArray().Where(n => n.GetProperty("kind").GetString() == "mention").ToList();
        Assert.Single(bell);
        Assert.Equal(1, (await Json(await b.GetAsync("/api/messages/unread"))).GetProperty("total").GetInt32());

        // Channels: one per visible product line, joined on demand and left like a group.
        var line = (await Json(await admin.PostAsJsonAsync("/api/eng/lines", new { name = "Test Pumps", description = "Test", isHidden = false }))).GetProperty("id").GetGuid();
        await admin.PostAsJsonAsync("/api/eng/lines", new { name = "Test Hidden", description = "Test", isHidden = true });
        var chans = (await Json(await c.GetAsync("/api/messages/channels"))).EnumerateArray().ToList();
        Assert.Equal(["Test Pumps"], chans.Select(x => x.GetProperty("name").GetString()!).ToArray());
        Assert.False(chans[0].GetProperty("joined").GetBoolean());
        var chan = (await Json(await c.PostAsync($"/api/messages/channels/{line}/join", null))).GetProperty("id").GetGuid();
        Assert.Equal(chan, (await Json(await a.PostAsync($"/api/messages/channels/{line}/join", null))).GetProperty("id").GetGuid());
        var mine = (await Json(await c.GetAsync("/api/messages/channels"))).EnumerateArray().Single();
        Assert.True(mine.GetProperty("joined").GetBoolean());
        Assert.Equal(2, mine.GetProperty("members").GetInt32());
        var listed = (await Json(await c.GetAsync("/api/messages/conversations"))).EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == chan);
        Assert.Equal("channel", listed.GetProperty("kind").GetString());
        Assert.Equal("Test Pumps", listed.GetProperty("name").GetString());
        // In a channel anyone who uses messages can be pulled in by a mention.
        (await Send(a, chan, "@Test Bob pumps question")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await b.GetAsync($"/api/messages/conversations/{chan}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/messages/conversations/{chan}/members/{(await Json(await c.GetAsync("/api/me"))).GetProperty("id").GetGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await a.DeleteAsync($"/api/messages/conversations/{chan}/members/{bId}")).StatusCode); // can't remove others
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsync($"/api/messages/channels/{Guid.NewGuid()}/join", null)).StatusCode);

        // Losing work order access shuts the order's chat, its unread count and its bell.
        var bobRole = (await Json(await admin.GetAsync("/api/roles"))).EnumerateArray().Single(r => r.GetProperty("name").GetString() == "Test Bob role").GetProperty("id").GetGuid();
        (await Send(a, chat, "@Test Bob one more")).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync($"/api/roles/{bobRole}", new { name = "Test Bob role", permissions = new[] { "messages.use" } })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/messages/conversations/{chat}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/messages/conversations/{chat}/messages")).StatusCode);
        Assert.DoesNotContain((await Json(await b.GetAsync("/api/messages/conversations"))).EnumerateArray(), x => x.GetProperty("id").GetGuid() == chat);
        _ = aId;
    }

    [Fact]
    public void The_longest_name_wins_a_mention()
    {
        string[] names = ["Ann", "Ann Lee", "Bo"];
        Assert.Equal(["Ann Lee"], MessageEndpoints.MentionedNames("hi @Ann Lee!", names).ToArray());
        Assert.Equal(new HashSet<string> { "Ann", "Ann Lee" }, MessageEndpoints.MentionedNames("@Ann and @Ann Lee", names));
        Assert.Empty(MessageEndpoints.MentionedNames("@Bob and @Annie", names));
        Assert.Equal(["Bo"], MessageEndpoints.MentionedNames("thanks @Bo.", names).ToArray());
    }
}
