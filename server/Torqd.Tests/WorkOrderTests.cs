using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Torqd.Tests;

[Collection("db")]
public class WorkOrderTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    static async Task<Guid> Type(HttpClient c, string name, string prefix, string kind, int next = 1)
    {
        var r = await c.PostAsJsonAsync("/api/wo-types", new { name, prefix, kind, color = "orange", isActive = true, nextNumber = next });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    static async Task<JsonElement> Create(HttpClient c, object body)
    {
        var r = await c.PostAsJsonAsync("/api/wo", body);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return await Json(r);
    }

    async Task<HttpClient> UserWith(HttpClient admin, string email, params string[] perms)
    {
        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test " + email, permissions = perms }));
        await admin.PostAsJsonAsync("/api/users", new { displayName = "Test " + email, email, isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" });
        var c = app.Client();
        await c.PostAsJsonAsync("/api/auth/login", new { email, password = "test-password-2" });
        return c;
    }

    static object Wo(Guid typeId, string title, Guid? partId = null, bool signOff = false, Guid? wi = null, Guid? form = null, object[]? parts = null, Guid[]? drawingIds = null) => new
    {
        typeId, title, partId, customer = (string?)null, quantity = (int?)null, notes = (string?)null, signOffRequired = signOff,
        workInstructionId = wi, validationFormId = form, parts, drawingIds,
    };

    [Fact]
    public async Task The_inspector_is_whoever_clocked_on_to_the_FAI_order_and_started_its_form()
    {
        var c = await app.SetupAdminAsync();
        var tech = await UserWith(c, "tech@example.test", "wo.view", "wo.work");
        using var book = new ClosedXML.Excel.XLWorkbook();
        book.AddWorksheet("Test Report").Cell("A8").Value = "Inspected By:";
        var bytes = new MemoryStream();
        book.SaveAs(bytes);
        var up = new MultipartFormDataContent { { new ByteArrayContent(bytes.ToArray()), "file", "Test Form.xlsx" }, { new StringContent("Test Form"), "title" }, { new StringContent("fai"), "kind" } };
        var blank = (await Json(await c.PostAsync("/api/forms", up))).GetProperty("id").GetGuid();
        var fai = await Type(c, "Test FAI", "TF", "fai");

        async Task<string> Inspector(Guid type, bool clockOn)
        {
            var wo = (await Create(c, Wo(type, "Test order", form: blank))).GetProperty("id").GetGuid();
            if (clockOn) Assert.Equal(HttpStatusCode.OK, (await tech.PostAsync($"/api/wo/{wo}/start", null)).StatusCode);
            var fill = await Json(await tech.PostAsync($"/api/wo/{wo}/validation/fill", null));
            var content = await tech.GetByteArrayAsync($"/api/wo-files/{fill.GetProperty("fileId").GetGuid()}/content");
            using var copy = new ClosedXML.Excel.XLWorkbook(new MemoryStream(content));
            return copy.Worksheet(1).Cell("B8").GetString();
        }

        Assert.Equal("Test tech@example.test", await Inspector(fai, clockOn: true));
        Assert.Equal("", await Inspector(fai, clockOn: false));
    }

    [Fact]
    public async Task Types_number_orders_and_new_orders_land_on_the_board_at_once()
    {
        var c = await app.SetupAdminAsync();
        var t = await Type(c, "Test Repair", "TR", "repair", next: 41);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync("/api/wo-types", new { name = "Other", prefix = "tr", kind = "standard", color = "orange", isActive = true, nextNumber = 1 })).StatusCode);

        var a = await Create(c, Wo(t, "Test order one", parts: [new { partNumber = "TEST-P1", description = "Test", quantity = 2, notes = (string?)null }]));
        var b = await Create(c, Wo(t, "Test order two"));
        // Numbered as Sequfloh numbers them: WO-prefix-yy-001 when the order has no part (or the line has no code).
        var stem = Torqd.Api.Work.WorkOrderEndpoints.NumberStem("TR", null, DateTime.UtcNow);
        Assert.Equal(stem + "001", a.GetProperty("number").GetString());
        Assert.Equal(stem + "002", b.GetProperty("number").GetString());

        var board = await Json(await c.GetAsync("/api/wo/board"));
        Assert.Equal(2, board.GetProperty("counts").GetProperty("unclaimed").GetInt32());
        var detail = await Json(await c.GetAsync($"/api/wo/{a.GetProperty("id").GetGuid()}"));
        Assert.False(detail.GetProperty("signOffRequired").GetBoolean());
        Assert.Equal(1, detail.GetProperty("parts").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("workInstruction").ValueKind);

        // A type with orders can't be deleted, only turned off.
        Assert.Equal(HttpStatusCode.Conflict, (await c.DeleteAsync($"/api/wo-types/{t}")).StatusCode);
        // The scanner finds an order by its exact number.
        var hits = await Json(await c.GetAsync($"/api/search?q={stem}002"));
        Assert.True(hits[0].GetProperty("exact").GetBoolean());
        Assert.Equal("wo", hits[0].GetProperty("kind").GetString());
    }

    [Fact]
    public async Task Due_date_is_optional_saved_listed_exported_and_cleared()
    {
        var c = await app.SetupAdminAsync();
        var t = await Type(c, "Test Due", "TD", "standard");
        var undated = await Create(c, Wo(t, "Test no due date"));
        var dated = await Create(c, new { typeId = t, title = "Test due", signOffRequired = false, dueDate = "2026-12-08" });
        var id = dated.GetProperty("id").GetGuid();

        Assert.Equal(JsonValueKind.Null, (await Json(await c.GetAsync($"/api/wo/{undated.GetProperty("id").GetGuid()}"))).GetProperty("dueDate").ValueKind);
        Assert.Equal("2026-12-08", (await Json(await c.GetAsync($"/api/wo/{id}"))).GetProperty("dueDate").GetString());
        var board = await Json(await c.GetAsync("/api/wo/board"));
        Assert.Contains(board.GetProperty("orders").EnumerateArray(), o => o.GetProperty("dueDate").ValueKind == JsonValueKind.String && o.GetProperty("dueDate").GetString() == "2026-12-08");
        Assert.Contains("12/08/2026", await c.GetStringAsync("/api/wo/export?format=csv"));
        var later = await Create(c, new { typeId = t, title = "Test due later", signOffRequired = false, dueDate = "2026-12-20" });

        var overdue = (await Json(await c.GetAsync("/api/wo?status=overdue&today=2026-12-09"))).EnumerateArray().Select(o => o.GetProperty("title").GetString()).ToList();
        Assert.Equal(["Test due"], overdue);
        Assert.Empty((await Json(await c.GetAsync("/api/wo?status=overdue&today=2026-12-08"))).EnumerateArray());
        var csv = await c.GetStringAsync("/api/wo/export?format=csv&status=overdue&today=2026-12-09");
        Assert.Contains("Test due,", csv);
        Assert.DoesNotContain("Test due later", csv);
        Assert.DoesNotContain("Test no due date", csv);
        var byDue = (await Json(await c.GetAsync("/api/wo?status=open&sort=due"))).EnumerateArray().Select(o => o.GetProperty("title").GetString()).ToList();
        Assert.Equal(["Test due", "Test due later", "Test no due date"], byDue);
        using (var wb = new ClosedXML.Excel.XLWorkbook(new MemoryStream(await c.GetByteArrayAsync("/api/wo/export?format=xlsx&sort=due"))))
            Assert.Equal(new DateTime(2026, 12, 8), wb.Worksheet(1).Cell(2, 9).GetDateTime());

        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/wo/{id}", new { title = "Test due", signOffRequired = false, dueDate = (string?)null })).StatusCode);
        Assert.Equal(JsonValueKind.Null, (await Json(await c.GetAsync($"/api/wo/{id}"))).GetProperty("dueDate").ValueKind);
    }

    [Fact]
    public async Task FAI_takes_the_drawing_only_from_an_existing_link_and_fills_a_copy_of_the_blank()
    {
        var c = await app.SetupAdminAsync();
        var fai = await Type(c, "Test FAI", "TF", "fai");
        var line = (await Json(await c.PostAsJsonAsync("/api/eng/lines", new { name = "Test Line", isHidden = false }))).GetProperty("id").GetGuid();
        async Task<Guid> Part(string pn, string? dwg) => (await Json(await c.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = pn, description = "Test", drawingNumber = dwg, customer = (string?)null, notes = (string?)null }))).GetProperty("id").GetGuid();
        var linked = await Part("TEST-100", "TD-100");
        var unlinked = await Part("TEST-200", "TD-100"); // same drawing number, but nobody linked it

        var form = new MultipartFormDataContent { { new StringContent("Released"), "status" }, { new ByteArrayContent("%PDF-1.4 test"u8.ToArray()), "files", "TD-100 test.pdf" }, { new StringContent("TD-100"), "numbers" }, { new StringContent("B"), "revisions" } };
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync("/api/eng/drawings/import", form)).StatusCode);
        var dwgId = (await Json(await c.GetAsync("/api/eng/drawings")))[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/eng/parts/{linked}/link", new { drawingId = dwgId })).StatusCode);

        // Validation forms come from the Forms library; forms assigned to the part's line come first, nothing is picked for you.
        async Task<Guid> Blank(string title, string kind, string file)
        {
            var up = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes("a,b\n1,2\n")), "file", file }, { new StringContent(title), "title" }, { new StringContent(kind), "kind" } };
            var r = await c.PostAsync("/api/forms", up);
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);
            return (await Json(r)).GetProperty("id").GetGuid();
        }
        var blankId = await Blank("Test FAI Report", "fai", "Test Blank Form.csv");
        var other = await Blank("Test Other Validation", "validation", "Test Other.csv");
        await Blank("Test General", "general", "Test General.csv");
        var before = await Json(await c.GetAsync($"/api/wo/validation-forms?partId={linked}"));
        Assert.Equal(0, before.GetProperty("assigned").GetArrayLength());
        Assert.Equal(2, before.GetProperty("others").GetArrayLength()); // general forms aren't validation forms
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/forms/assignments", new { productLineId = line, templateId = blankId })).StatusCode);
        var forms = await Json(await c.GetAsync($"/api/wo/validation-forms?partId={linked}"));
        Assert.Equal(blankId, forms.GetProperty("assigned")[0].GetProperty("id").GetGuid());
        Assert.Equal(other, forms.GetProperty("others")[0].GetProperty("id").GetGuid());

        var w1 = (await Create(c, Wo(fai, "Test first article", linked, form: blankId))).GetProperty("id").GetGuid();
        var w2 = (await Create(c, Wo(fai, "Test first article two", unlinked))).GetProperty("id").GetGuid();
        var d1 = await Json(await c.GetAsync($"/api/wo/{w1}"));
        Assert.Equal("TD-100", d1.GetProperty("drawing").GetProperty("number").GetString());
        Assert.Equal("B", d1.GetProperty("drawing").GetProperty("revision").GetString());
        Assert.Equal(1, d1.GetProperty("drawings").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, (await Json(await c.GetAsync($"/api/wo/{w2}"))).GetProperty("drawing").ValueKind);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/api/wo/{w1}/drawing/file")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/api/wo/{w1}/drawing/file?drawingId={dwgId}")).StatusCode);

        var fill = await Json(await c.PostAsync($"/api/wo/{w1}/validation/fill", null));
        Assert.True(fill.GetProperty("created").GetBoolean());
        var copyId = fill.GetProperty("fileId").GetGuid();
        Assert.NotEqual(blankId, copyId);
        var again = await Json(await c.PostAsync($"/api/wo/{w1}/validation/fill", null));
        Assert.Equal(copyId, again.GetProperty("fileId").GetGuid());

        // Saving a filled copy adds a version to the copy; the blank stays at version 1.
        var filled = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes("a,b\n9,9\n")), "file", "anything.csv" } };
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/wo-files/{copyId}/version", filled)).StatusCode);
        Assert.Equal(1, (await Json(await c.GetAsync($"/api/forms/{blankId}"))).GetProperty("template").GetProperty("version").GetInt32());
        var onOrder = await Json(await c.GetAsync($"/api/wo/{w1}"));
        Assert.Equal(copyId, onOrder.GetProperty("filledForm").GetProperty("id").GetGuid());
        // The filled copy is also saved alongside its blank in the Forms library.
        var alongside = await Json(await c.GetAsync($"/api/forms/filled?templateId={blankId}"));
        Assert.Equal(1, alongside.GetArrayLength());
        var faiStem = Torqd.Api.Work.WorkOrderEndpoints.NumberStem("TF", null, DateTime.UtcNow);
        Assert.Equal(faiStem + "001", alongside[0].GetProperty("workOrderNumber").GetString());
        // w2 already used 002 (same type, no line code); a duplicate of w1 takes the next number and keeps the linked drawing
        var copy = await Json(await c.PostAsync($"/api/wo/{w1}/duplicate", null));
        Assert.Equal(faiStem + "003", copy.GetProperty("number").GetString());
        Assert.Equal("TD-100", (await Json(await c.GetAsync($"/api/wo/{copy.GetProperty("id").GetGuid()}"))).GetProperty("drawing").GetProperty("number").GetString());
        Assert.Equal("Test Blank Form.csv", (await Json(await c.GetAsync($"/api/wo-files/{copyId}"))).GetProperty("file").GetProperty("name").GetString());

        // Order files live on the order, not in the File Explorer.
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/files/{copyId}")).StatusCode);
        var root = await Json(await c.GetAsync("/api/files/browse"));
        Assert.Equal(0, root.GetProperty("files").GetArrayLength());
    }

    [Fact]
    public async Task The_floor_tracks_crew_clocks_sign_off_and_the_closer()
    {
        var admin = await app.SetupAdminAsync();
        var t = await Type(admin, "Test Rework", "TW", "standard");
        var tech = await UserWith(admin, "tech@example.test", "wo.view", "wo.work", "time.log");
        var id = (await Create(admin, Wo(t, "Test rework", signOff: true))).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.OK, (await tech.PostAsync($"/api/wo/{id}/start", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/wo/{id}/start", null)).StatusCode);
        var d = await Json(await admin.GetAsync($"/api/wo/{id}"));
        Assert.Equal("In work", d.GetProperty("status").GetString());
        Assert.Equal(2, d.GetProperty("card").GetProperty("crew").GetArrayLength());
        Assert.Equal(2, d.GetProperty("card").GetProperty("running").GetArrayLength());
        Assert.Equal(2, (await Json(await admin.GetAsync("/api/wo/board"))).GetProperty("onFloor").GetArrayLength());

        // Closing is standard. Sign-off was turned on, so close still waits for it.
        Assert.Equal(HttpStatusCode.Conflict, (await tech.PostAsJsonAsync($"/api/wo/{id}/close", new { reason = (string?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/wo/{id}/close", new { reason = (string?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/wo/{id}/signoff", new { reason = "Test sign-off" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/wo/{id}/close", new { reason = "Test done" })).StatusCode);

        d = await Json(await admin.GetAsync($"/api/wo/{id}"));
        Assert.Equal("Closed", d.GetProperty("status").GetString());
        Assert.Equal("Test Admin", d.GetProperty("closedByName").GetString()[..10]);
        Assert.Equal(0, d.GetProperty("card").GetProperty("running").GetArrayLength());
        Assert.Equal(1, (await Json(await admin.GetAsync("/api/wo/board"))).GetProperty("counts").GetProperty("closedToday").GetInt32());
        Assert.Equal(HttpStatusCode.Conflict, (await tech.PostAsync($"/api/wo/{id}/start", null)).StatusCode);
    }

    [Fact]
    public async Task Time_blocks_overlaps_and_corrections_apply_only_when_approved()
    {
        var admin = await app.SetupAdminAsync();
        var tech = await UserWith(admin, "tech2@example.test", "time.log");
        var day = DateTime.UtcNow.Date.AddDays(-1);
        var r = await tech.PostAsJsonAsync("/api/time/entries", new { activity = "Test general work", startedAt = day.AddHours(8), endedAt = day.AddHours(10) });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var entry = (await Json(r)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await tech.PostAsJsonAsync("/api/time/entries", new { activity = "Test overlap", startedAt = day.AddHours(9), endedAt = day.AddHours(11) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await tech.PostAsJsonAsync("/api/time/entries", new { startedAt = day.AddHours(12), endedAt = day.AddHours(13) })).StatusCode);

        // Only their own time, and no direct edits.
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync($"/api/time/entries?userId={Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.PutAsJsonAsync($"/api/time/entries/{entry}", new { activity = "x", startedAt = day.AddHours(8), endedAt = day.AddHours(9) })).StatusCode);

        var c = await Json(await tech.PostAsJsonAsync($"/api/time/entries/{entry}/corrections", new { startedAt = day.AddHours(7), endedAt = day.AddHours(10), reason = "Test: forgot to clock in" }));
        var mine = await Json(await tech.GetAsync("/api/time/entries"));
        Assert.Equal(day.AddHours(8), mine[0].GetProperty("startedAt").GetDateTime().ToUniversalTime());
        Assert.True(mine[0].GetProperty("pendingCorrection").GetBoolean());

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/time/corrections/{c.GetProperty("id").GetGuid()}/approve", new { note = (string?)null })).StatusCode);
        mine = await Json(await tech.GetAsync("/api/time/entries"));
        Assert.Equal(day.AddHours(7), mine[0].GetProperty("startedAt").GetDateTime().ToUniversalTime());

        // One running clock per person.
        await tech.PostAsJsonAsync("/api/time/clock/start", new { activity = "Test A" });
        await tech.PostAsJsonAsync("/api/time/clock/start", new { activity = "Test B" });
        var running = await Json(await tech.GetAsync("/api/time/running"));
        Assert.Equal("Test B", running.GetProperty("running").GetProperty("activity").GetString());
    }

    [Fact]
    public async Task An_order_without_a_separate_sign_off_is_signed_off_by_whoever_closes_it()
    {
        var admin = await app.SetupAdminAsync();
        var t = await Type(admin, "Test Plain", "TP", "standard");
        var tech = await UserWith(admin, "closer@example.test", "wo.view", "wo.work", "wo.close", "time.log");
        var id = (await Create(admin, Wo(t, "Test plain order"))).GetProperty("id").GetGuid();
        var d = await Json(await admin.GetAsync($"/api/wo/{id}"));
        Assert.Equal(JsonValueKind.Null, d.GetProperty("signedOffAt").ValueKind);

        Assert.Equal(HttpStatusCode.OK, (await tech.PostAsJsonAsync($"/api/wo/{id}/close", new { reason = (string?)null })).StatusCode);
        d = await Json(await admin.GetAsync($"/api/wo/{id}"));
        Assert.Equal("Closed", d.GetProperty("status").GetString());
        Assert.False(d.GetProperty("signOffRequired").GetBoolean());
        Assert.Equal("Test closer@example.test", d.GetProperty("signedOffByName").GetString());
        Assert.Equal("Completed", d.GetProperty("signOffNote").GetString());
        Assert.Equal(JsonValueKind.String, d.GetProperty("signedOffAt").ValueKind);

        // Reopening clears that completion sign-off so it is given again at the next close.
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/wo/{id}/reopen", null)).StatusCode);
        d = await Json(await admin.GetAsync($"/api/wo/{id}"));
        Assert.Equal(JsonValueKind.Null, d.GetProperty("signedOffAt").ValueKind);
    }

    [Fact]
    public async Task Part_numbers_edit_matched_number_goes_on_the_order_and_the_number_can_be_changed()
    {
        var c = await app.SetupAdminAsync();
        var line = (await Json(await c.PostAsJsonAsync("/api/eng/lines", new { name = "Test Line", isHidden = false }))).GetProperty("id").GetGuid();
        var part = (await Json(await c.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = "TEST-M1", description = "Test" }))).GetProperty("id").GetGuid();
        object Save(object numbers) => new { productLineId = line, partNumber = "TEST-M1", description = "Test", numbers };

        // (c) the part's other numbers: unknown field and too long refused, blank clears
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync($"/api/eng/parts/{part}", Save(new Dictionary<string, string> { ["nope"] = "X" }))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync($"/api/eng/parts/{part}", Save(new Dictionary<string, string> { ["orNumber"] = new string('9', 101) }))).StatusCode);
        Assert.True((await c.PutAsJsonAsync($"/api/eng/parts/{part}", Save(new Dictionary<string, string> { ["orNumber"] = " TEST-OR7 ", ["napaUs"] = "TEST-NU" }))).IsSuccessStatusCode);
        var d = await Json(await c.GetAsync($"/api/eng/parts/{part}"));
        Assert.Contains(d.GetProperty("numbers").EnumerateArray(), n => n.GetProperty("key").GetString() == "orNumber" && n.GetProperty("value").GetString() == "TEST-OR7");
        Assert.Contains(d.GetProperty("numberFields").EnumerateArray(), n => n.GetProperty("key").GetString() == "orNumber");
        Assert.True((await c.PutAsJsonAsync($"/api/eng/parts/{part}", Save(new Dictionary<string, string> { ["napaUs"] = "" }))).IsSuccessStatusCode);
        d = await Json(await c.GetAsync($"/api/eng/parts/{part}"));
        Assert.Equal(new[] { "orNumber" }, d.GetProperty("numbers").EnumerateArray().Select(n => n.GetProperty("key").GetString()!).ToArray());

        // (b) found by its OR #: the picker says so, the order carries the OR #; the work order number uses the line code when set, otherwise WO-prefix-yy-001
        var hit = (await Json(await c.GetAsync("/api/wo/parts?q=test-or7"))).EnumerateArray().Single();
        Assert.Equal("TEST-OR7", hit.GetProperty("matched").GetProperty("number").GetString());
        Assert.Equal("OR #", hit.GetProperty("matched").GetProperty("label").GetString());
        var t = await Type(c, "Test Repair", "TR", "repair");
        var a = await Create(c, new { typeId = t, title = "Test order", partId = part, partNumber = "test-or7", signOffRequired = false });
        Assert.Equal("TEST-OR7", (await Json(await c.GetAsync($"/api/wo/{a.GetProperty("id").GetGuid()}"))).GetProperty("partNumber").GetString());
        var stem = Torqd.Api.Work.WorkOrderEndpoints.NumberStem("TR", null, DateTime.UtcNow);
        Assert.Equal(stem + "001", a.GetProperty("number").GetString());
        var b = await Create(c, new { typeId = t, title = "Test order two", partId = part, partNumber = "NOT-ITS", signOffRequired = false });
        Assert.Equal("TEST-M1", (await Json(await c.GetAsync($"/api/wo/{b.GetProperty("id").GetGuid()}"))).GetProperty("partNumber").GetString());

        // (a) the number can be changed: blank refused, another order's number refused (any case), a case-only change allowed
        var id = a.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync($"/api/wo/{id}/number", new { number = "  " })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PutAsJsonAsync($"/api/wo/{id}/number", new { number = b.GetProperty("number").GetString()!.ToLowerInvariant() })).StatusCode);
        var lower = a.GetProperty("number").GetString()!.ToLowerInvariant();
        var r = await Json(await c.PutAsJsonAsync($"/api/wo/{id}/number", new { number = lower }));
        Assert.True(r.GetProperty("changed").GetBoolean());
        Assert.True((await c.PutAsJsonAsync($"/api/wo/{id}/number", new { number = " TEST-WO-1 " })).IsSuccessStatusCode);
        Assert.Equal("TEST-WO-1", (await Json(await c.GetAsync($"/api/wo/{id}"))).GetProperty("number").GetString());
        var viewer = await UserWith(c, "viewer@test.local", "wo.view");
        Assert.True((await viewer.PutAsJsonAsync($"/api/wo/{id}/number", new { number = "TEST-WO-2" })).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.DeleteAsync($"/api/wo/{id}")).StatusCode);
    }

    [Fact]
    public async Task New_orders_use_the_product_line_code_and_deleted_numbers_are_not_reused()
    {
        var c = await app.SetupAdminAsync();
        var line = (await Json(await c.PostAsJsonAsync("/api/eng/lines", new { name = "Test CSA", isHidden = false, numberCode = "csa" }))).GetProperty("id").GetGuid();
        var lines = await Json(await c.GetAsync("/api/eng/lines"));
        Assert.Equal("CSA", lines.EnumerateArray().Single(l => l.GetProperty("id").GetGuid() == line).GetProperty("numberCode").GetString());
        var part = (await Json(await c.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = "TEST-P1", description = "Test" }))).GetProperty("id").GetGuid();
        var typ = await Type(c, "Test Validation", "VAL", "standard");
        var stem = Torqd.Api.Work.WorkOrderEndpoints.NumberStem("VAL", "CSA", DateTime.UtcNow);
        var a = await Create(c, Wo(typ, "Test with line code", partId: part));
        Assert.Equal(stem + "001", a.GetProperty("number").GetString());
        var b = await Create(c, Wo(typ, "Test with line code two", partId: part));
        Assert.Equal(stem + "002", b.GetProperty("number").GetString());

        // no part: falls back to WO-prefix-yy-001 (no line code in the number)
        var none = Torqd.Api.Work.WorkOrderEndpoints.NumberStem("VAL", null, DateTime.UtcNow);
        var c1 = await Create(c, Wo(typ, "Test without a part"));
        Assert.Equal(none + "001", c1.GetProperty("number").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/wo/{b.GetProperty("id").GetGuid()}")).StatusCode);
        var d = await Create(c, Wo(typ, "Test after delete", partId: part));
        Assert.Equal(stem + "003", d.GetProperty("number").GetString());
    }


    [Fact]
    public async Task Work_orders_can_link_and_unlink_drawings()
    {
        var c = await app.SetupAdminAsync();
        var t = await Type(c, "Test Standard", "TS", "standard");
        var line = (await Json(await c.PostAsJsonAsync("/api/eng/lines", new { name = "Test Line", isHidden = false }))).GetProperty("id").GetGuid();
        var part = (await Json(await c.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = "TEST-300", description = "Test", drawingNumber = "TD-200", customer = (string?)null, notes = (string?)null }))).GetProperty("id").GetGuid();
        async Task<Guid> Import(string number, string rev, string file, Guid? folderId = null)
        {
            var form = new MultipartFormDataContent { { new StringContent("Released"), "status" }, { new ByteArrayContent("%PDF-1.4 test"u8.ToArray()), "files", file }, { new StringContent(number), "numbers" }, { new StringContent(rev), "revisions" } };
            if (folderId is { } fid) form.Add(new StringContent(fid.ToString()), "folderId");
            Assert.Equal(HttpStatusCode.OK, (await c.PostAsync("/api/eng/drawings/import", form)).StatusCode);
            var rows = await Json(await c.GetAsync($"/api/eng/drawings?q={number}"));
            return rows[0].GetProperty("id").GetGuid();
        }
        var rootFolder = (await Json(await c.PostAsJsonAsync("/api/eng/drawings/folders", new { name = "CSA Drawings" }))).GetProperty("id").GetGuid();
        var subFolder = (await Json(await c.PostAsJsonAsync("/api/eng/drawings/folders", new { name = "NAPA CSA drawings 1", parentId = rootFolder }))).GetProperty("id").GetGuid();
        var a = await Import("TD-200", "A", "TD-200 test.pdf", rootFolder);
        var b = await Import("TD-201", "C", "TD-201 test.pdf", subFolder);
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/eng/parts/{part}/link", new { drawingId = a })).StatusCode);

        var id = (await Create(c, Wo(t, "Test standard order", part))).GetProperty("id").GetGuid();
        var before = await Json(await c.GetAsync($"/api/wo/{id}"));
        Assert.Equal(JsonValueKind.Null, before.GetProperty("drawing").ValueKind);
        Assert.Equal(0, before.GetProperty("drawings").GetArrayLength());
        Assert.Equal(a, before.GetProperty("partDrawings")[0].GetProperty("id").GetGuid());

        Assert.Equal(0, (await Json(await c.GetAsync("/api/wo/drawings"))).GetArrayLength());
        var hits = await Json(await c.GetAsync("/api/wo/drawings?q=TD-20"));
        Assert.Equal(2, hits.GetArrayLength());
        var hitB = hits.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == b);
        Assert.Equal("CSA Drawings/NAPA CSA drawings 1", hitB.GetProperty("folderPath").GetString());
        Assert.Equal("CSA Drawings", hits.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == a).GetProperty("folderPath").GetString());
        var onPart = await Json(await c.GetAsync($"/api/wo/parts/{part}/drawings"));
        Assert.Equal(a, onPart[0].GetProperty("id").GetGuid());
        Assert.Equal("CSA Drawings", onPart[0].GetProperty("folderPath").GetString());

        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/wo/{id}/drawings", new { drawingId = a })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/wo/{id}/drawings", new { drawingId = b })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/wo/{id}/drawings", new { drawingId = a })).StatusCode); // already linked is fine
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"/api/wo/{id}/drawings", new { drawingId = Guid.NewGuid() })).StatusCode);

        var after = await Json(await c.GetAsync($"/api/wo/{id}"));
        Assert.Equal(2, after.GetProperty("drawings").GetArrayLength());
        Assert.Equal("TD-200", after.GetProperty("drawing").GetProperty("number").GetString());
        Assert.Equal("A", after.GetProperty("drawing").GetProperty("revision").GetString());
        Assert.Equal("CSA Drawings", after.GetProperty("drawings").EnumerateArray().Single(x => x.GetProperty("number").GetString() == "TD-200").GetProperty("folderPath").GetString());
        Assert.Equal("CSA Drawings/NAPA CSA drawings 1", after.GetProperty("drawings").EnumerateArray().Single(x => x.GetProperty("number").GetString() == "TD-201").GetProperty("folderPath").GetString());
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/api/wo/{id}/drawing/file")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/api/wo/{id}/drawing/file?drawingId={b}")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/wo/{id}/drawings/{a}")).StatusCode);
        var left = await Json(await c.GetAsync($"/api/wo/{id}"));
        Assert.Equal(1, left.GetProperty("drawings").GetArrayLength());
        Assert.Equal("TD-201", left.GetProperty("drawing").GetProperty("number").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/wo/{id}/drawings/{b}")).StatusCode);
        Assert.Equal(JsonValueKind.Null, (await Json(await c.GetAsync($"/api/wo/{id}"))).GetProperty("drawing").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/wo/{id}/drawing/file")).StatusCode);
    }

    [Fact]
    public async Task Work_completed_and_findings_can_be_saved_and_stay_blank_when_empty()
    {
        var c = await app.SetupAdminAsync();
        var t = await Type(c, "Test Inspection", "TI", "standard");
        var id = (await Create(c, new
        {
            typeId = t, title = "Test inspection", partId = (Guid?)null, customer = (string?)null, quantity = (int?)null,
            notes = (string?)null, workCompleted = "Replaced the seal", findings = "Leak at the housing, now sealed",
            signOffRequired = false, workInstructionId = (Guid?)null, validationFormId = (Guid?)null, parts = (object[]?)null,
        })).GetProperty("id").GetGuid();
        var d = await Json(await c.GetAsync($"/api/wo/{id}"));
        Assert.Equal("Replaced the seal", d.GetProperty("workCompleted").GetString());
        Assert.Equal("Leak at the housing, now sealed", d.GetProperty("findings").GetString());

        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/wo/{id}", new { title = "Test inspection", signOffRequired = false, workCompleted = "Also torqued the cover", findings = "Pass after retest" })).StatusCode);
        d = await Json(await c.GetAsync($"/api/wo/{id}"));
        Assert.Equal("Also torqued the cover", d.GetProperty("workCompleted").GetString());
        Assert.Equal("Pass after retest", d.GetProperty("findings").GetString());

        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/wo/{id}", new { title = "Test inspection", signOffRequired = false, workCompleted = "  ", findings = "" })).StatusCode);
        d = await Json(await c.GetAsync($"/api/wo/{id}"));
        Assert.Equal(JsonValueKind.Null, d.GetProperty("workCompleted").ValueKind);
        Assert.Equal(JsonValueKind.Null, d.GetProperty("findings").ValueKind);

        var tooLong = new string('x', 4001);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync($"/api/wo/{id}", new { title = "Test inspection", signOffRequired = false, workCompleted = tooLong })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync($"/api/wo/{id}", new { title = "Test inspection", signOffRequired = false, findings = tooLong })).StatusCode);

        var blank = await Json(await c.GetAsync($"/api/wo/{(await Create(c, Wo(t, "Test blank"))).GetProperty("id").GetGuid()}"));
        Assert.Equal(JsonValueKind.Null, blank.GetProperty("workCompleted").ValueKind);
        Assert.Equal(JsonValueKind.Null, blank.GetProperty("findings").ValueKind);
    }

    [Fact]
    public async Task Assign_to_and_site_save_on_create_and_update_for_every_work_order_kind()
    {
        var c = await app.SetupAdminAsync();
        var role = (await Json(await c.PostAsJsonAsync("/api/roles", new { name = "Test Site Tech", permissions = new[] { "wo.view", "wo.create" } }))).GetProperty("id").GetGuid();
        var plant = (await Json(await c.PostAsJsonAsync("/api/sites", new { name = "Test Plant", isMain = false }))).GetProperty("id").GetGuid();
        var other = (await Json(await c.PostAsJsonAsync("/api/sites", new { name = "Test Annex", isMain = false }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await c.PostAsJsonAsync("/api/users", new { displayName = "Test Tech", email = "tech.assign@example.test", isActive = true, roleIds = new[] { role }, mustChangePassword = false, password = "test-password-2", siteId = plant })).StatusCode);
        var tech = (await Json(await c.GetAsync("/api/users"))).EnumerateArray().Single(u => u.GetProperty("email").GetString() == "tech.assign@example.test").GetProperty("id").GetGuid();
        var maker = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await maker.PostAsJsonAsync("/api/auth/login", new { email = "tech.assign@example.test", password = "test-password-2" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await maker.GetAsync("/api/wo/people")).StatusCode);
        Assert.Contains((await Json(await maker.GetAsync("/api/sites/options"))).EnumerateArray(), s => s.GetProperty("name").GetString() == "Test Plant");

        var standard = await Type(c, "Test Standard", "TS", "standard");
        var plain = await Json(await maker.GetAsync($"/api/wo/{(await Create(maker, Wo(standard, "Test unassigned"))).GetProperty("id").GetGuid()}"));
        Assert.Equal(JsonValueKind.Null, plain.GetProperty("siteId").ValueKind);
        Assert.Empty(plain.GetProperty("card").GetProperty("crew").EnumerateArray());

        async Task Check(Guid typeId, string title)
        {
            var made = await Create(c, new { typeId, title, signOffRequired = false, assignedUserId = tech, siteId = plant });
            var d = await Json(await c.GetAsync($"/api/wo/{made.GetProperty("id").GetGuid()}"));
            Assert.Equal("New", d.GetProperty("status").GetString());
            Assert.Equal(plant, d.GetProperty("siteId").GetGuid());
            Assert.Equal("Test Plant", d.GetProperty("siteName").GetString());
            Assert.Equal(plant, d.GetProperty("card").GetProperty("siteId").GetGuid());
            var crew = d.GetProperty("card").GetProperty("crew").EnumerateArray().ToList();
            Assert.Single(crew);
            Assert.Equal(tech, crew[0].GetProperty("userId").GetGuid());
            Assert.Equal("Test Tech", crew[0].GetProperty("userName").GetString());
        }
        await Check(standard, "Test standard assigned");
        await Check(await Type(c, "Test Repair", "TR", "repair"), "Test repair assigned");
        await Check(await Type(c, "Test FAI", "TF", "fai"), "Test fai assigned");

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/wo", new { typeId = standard, title = "Test bad site", signOffRequired = false, siteId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/wo", new { typeId = standard, title = "Test bad person", signOffRequired = false, assignedUserId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/users/{tech}", new { displayName = "Test Tech", email = "tech.assign@example.test", isActive = false, roleIds = new[] { role }, siteId = plant })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/wo", new { typeId = standard, title = "Test inactive", signOffRequired = false, assignedUserId = tech })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/users/{tech}", new { displayName = "Test Tech", email = "tech.assign@example.test", isActive = true, roleIds = new[] { role }, siteId = plant })).StatusCode);

        var id = (await Json(await c.GetAsync("/api/wo?status=open"))).EnumerateArray().Single(o => o.GetProperty("title").GetString() == "Test standard assigned").GetProperty("id").GetGuid();
        Assert.Equal("Test Plant", (await Json(await c.GetAsync("/api/wo?status=open"))).EnumerateArray().Single(o => o.GetProperty("id").GetGuid() == id).GetProperty("siteName").GetString());
        Assert.Contains("Test Plant", await c.GetStringAsync("/api/wo/export?format=csv"));
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/wo/{id}", new { title = "Test standard assigned", signOffRequired = false, siteId = other })).StatusCode);
        Assert.Equal("Test Annex", (await Json(await c.GetAsync($"/api/wo/{id}"))).GetProperty("siteName").GetString());
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/wo/{id}", new { title = "Test standard assigned", signOffRequired = false, siteId = (Guid?)null })).StatusCode);
        Assert.Equal(JsonValueKind.Null, (await Json(await c.GetAsync($"/api/wo/{id}"))).GetProperty("siteId").ValueKind);
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/wo/{id}", new { title = "Test standard assigned", signOffRequired = false, siteId = plant })).StatusCode);

        var copy = (await Json(await c.PostAsync($"/api/wo/{id}/duplicate", null))).GetProperty("id").GetGuid();
        var copied = await Json(await c.GetAsync($"/api/wo/{copy}"));
        Assert.Equal(plant, copied.GetProperty("siteId").GetGuid());
        Assert.Empty(copied.GetProperty("card").GetProperty("crew").EnumerateArray());

        Assert.Equal(HttpStatusCode.Conflict, (await c.DeleteAsync($"/api/sites/{plant}")).StatusCode);
        Assert.Equal(plant, (await Json(await c.GetAsync($"/api/wo/{id}"))).GetProperty("siteId").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/users/{tech}", new { displayName = "Test Tech", email = "tech.assign@example.test", isActive = true, roleIds = new[] { role }, siteId = (Guid?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/sites/{plant}")).StatusCode);
        Assert.Equal(JsonValueKind.Null, (await Json(await c.GetAsync($"/api/wo/{id}"))).GetProperty("siteId").ValueKind);
        Assert.Equal(JsonValueKind.Null, (await Json(await c.GetAsync($"/api/wo/{copy}"))).GetProperty("siteId").ValueKind);
    }

    [Fact]
    public async Task Inspection_request_saves_assignee_and_site_and_carries_them_onto_the_work_order()
    {
        var c = await app.SetupAdminAsync();
        var me = (await Json(await c.GetAsync("/api/me"))).GetProperty("id").GetGuid();
        var line = (await Json(await c.PostAsJsonAsync("/api/eng/lines", new { name = "Test Line", isHidden = false }))).GetProperty("id").GetGuid();
        var part = (await Json(await c.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = "TEST-IR", description = "Test", drawingNumber = (string?)null, customer = (string?)null, notes = (string?)null }))).GetProperty("id").GetGuid();
        var site = (await Json(await c.PostAsJsonAsync("/api/sites", new { name = "Test Dock", isMain = false }))).GetProperty("id").GetGuid();
        var moved = (await Json(await c.PostAsJsonAsync("/api/sites", new { name = "Test Yard", isMain = false }))).GetProperty("id").GetGuid();
        var type = await Type(c, "Inspection request", "IR", "standard");

        var blankRes = await c.PostAsJsonAsync("/api/inspections", new { partId = part, quantity = 1, reason = "Test blank", priority = "Normal", include8D = false });
        Assert.Equal(HttpStatusCode.Created, blankRes.StatusCode);
        var blankId = (await Json(blankRes)).GetProperty("id").GetGuid();
        var blankDetail = await Json(await c.GetAsync($"/api/inspections/{blankId}"));
        Assert.Equal(JsonValueKind.Null, blankDetail.GetProperty("assignedUserId").ValueKind);
        Assert.Equal(JsonValueKind.Null, blankDetail.GetProperty("siteId").ValueKind);

        var made = await Json(await c.PostAsJsonAsync("/api/inspections", new { partId = part, quantity = 4, reason = "Test incoming", priority = "Normal", include8D = false, assignedUserId = me, siteId = site }));
        var id = made.GetProperty("id").GetGuid();
        var detail = await Json(await c.GetAsync($"/api/inspections/{id}"));
        Assert.Equal(me, detail.GetProperty("assignedUserId").GetGuid());
        Assert.Equal("Test Admin", detail.GetProperty("assignedUserName").GetString());
        Assert.Equal(site, detail.GetProperty("siteId").GetGuid());
        Assert.Equal("Test Dock", detail.GetProperty("siteName").GetString());
        Assert.Contains((await Json(await c.GetAsync("/api/inspections?status=open"))).EnumerateArray(), r => r.GetProperty("id").GetGuid() == id && r.GetProperty("siteName").GetString() == "Test Dock");

        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/inspections/{id}", new { partId = part, quantity = 4, reason = "Test incoming", priority = "Normal", include8D = false, assignedUserId = me, siteId = moved })).StatusCode);
        Assert.Equal("Test Yard", (await Json(await c.GetAsync($"/api/inspections/{id}"))).GetProperty("siteName").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/inspections", new { partId = part, quantity = 1, reason = "Test bad", priority = "Normal", include8D = false, siteId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/inspections/{id}", new { partId = part, quantity = 4, reason = "Test incoming", priority = "Normal", include8D = false, assignedUserId = me, siteId = site })).StatusCode);

        var wo = await Json(await c.PostAsJsonAsync($"/api/inspections/{id}/convert", new { typeId = type }));
        var order = await Json(await c.GetAsync($"/api/wo/{wo.GetProperty("id").GetGuid()}"));
        Assert.Equal(site, order.GetProperty("siteId").GetGuid());
        Assert.Equal("Test Dock", order.GetProperty("siteName").GetString());
        Assert.Equal(me, order.GetProperty("card").GetProperty("crew")[0].GetProperty("userId").GetGuid());

        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/sites/{site}")).StatusCode);
        Assert.Equal(JsonValueKind.Null, (await Json(await c.GetAsync($"/api/inspections/{id}"))).GetProperty("siteId").ValueKind);
        Assert.Equal(JsonValueKind.Null, (await Json(await c.GetAsync($"/api/wo/{wo.GetProperty("id").GetGuid()}"))).GetProperty("siteId").ValueKind);
    }

    [Fact]
    public async Task Repair_order_from_an_ncr_saves_assignee_and_site()
    {
        var c = await app.SetupAdminAsync();
        var me = (await Json(await c.GetAsync("/api/me"))).GetProperty("id").GetGuid();
        var line = (await Json(await c.PostAsJsonAsync("/api/eng/lines", new { name = "Test Line", isHidden = false }))).GetProperty("id").GetGuid();
        var part = (await Json(await c.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = "TEST-NCR", description = "Test", drawingNumber = (string?)null, customer = (string?)null, notes = (string?)null }))).GetProperty("id").GetGuid();
        var site = (await Json(await c.PostAsJsonAsync("/api/sites", new { name = "Test Bench", isMain = false }))).GetProperty("id").GetGuid();
        var repair = await Type(c, "Test Repair", "RP", "repair");
        var ncr = await Json(await c.PostAsJsonAsync("/api/ncr", new { partId = part, quantityAffected = 1, found = "Test crack", foundByName = "Test Admin" }));
        var ncrId = ncr.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/ncr/{ncrId}/decision", new { repairable = "Yes" })).StatusCode);
        var wo = await Json(await c.PostAsJsonAsync($"/api/ncr/{ncrId}/repair", new { typeId = repair, assignedUserId = me, siteId = site }));
        var order = await Json(await c.GetAsync($"/api/wo/{wo.GetProperty("id").GetGuid()}"));
        Assert.Equal("repair", order.GetProperty("kind").GetString());
        Assert.Equal(site, order.GetProperty("siteId").GetGuid());
        Assert.Equal("Test Bench", order.GetProperty("siteName").GetString());
        Assert.Equal(me, order.GetProperty("card").GetProperty("crew")[0].GetProperty("userId").GetGuid());

        var second = await Json(await c.PostAsJsonAsync("/api/ncr", new { partId = part, quantityAffected = 1, found = "Test scratch", foundByName = "Test Admin" }));
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/ncr/{second.GetProperty("id").GetGuid()}/decision", new { repairable = "Yes" })).StatusCode);
        var bare = await Json(await c.PostAsJsonAsync($"/api/ncr/{second.GetProperty("id").GetGuid()}/repair", new { typeId = repair }));
        var bareOrder = await Json(await c.GetAsync($"/api/wo/{bare.GetProperty("id").GetGuid()}"));
        Assert.Equal(JsonValueKind.Null, bareOrder.GetProperty("siteId").ValueKind);
        Assert.Empty(bareOrder.GetProperty("card").GetProperty("crew").EnumerateArray());
    }
}
