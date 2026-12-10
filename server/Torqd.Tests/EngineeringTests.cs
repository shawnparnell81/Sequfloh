using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;

namespace Torqd.Tests;

[Collection("db")]
public class EngineeringTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    static byte[] Text(string s) => Encoding.UTF8.GetBytes(s);

    static async Task<Guid> Line(HttpClient c, string name)
    {
        var r = await c.PostAsJsonAsync("/api/eng/lines", new { name, description = (string?)null, isHidden = false });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    static async Task<Guid> Part(HttpClient c, Guid line, string pn, string? dwg = null)
    {
        var r = await c.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = pn, description = "Test part", drawingNumber = dwg, customer = (string?)null, notes = (string?)null });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    static async Task<JsonElement> ImportDrawings(HttpClient c, string status, params (string file, string number, string rev, byte[] bytes)[] rows)
    {
        var form = new MultipartFormDataContent { { new StringContent(status), "status" } };
        foreach (var (file, number, rev, bytes) in rows)
        {
            form.Add(new ByteArrayContent(bytes), "files", file);
            form.Add(new StringContent(number), "numbers");
            form.Add(new StringContent(rev), "revisions");
        }
        var r = await c.PostAsync("/api/eng/drawings/import", form);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return await Json(r);
    }

    static async Task<JsonElement> ImportParts(HttpClient c, Guid line, string fileName, byte[] bytes, bool confirm)
    {
        var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(bytes), "file", fileName },
            { new StringContent(line.ToString()), "lineId" },
            { new StringContent(confirm ? "true" : "false"), "confirm" },
        };
        var r = await c.PostAsync("/api/eng/parts/import", form);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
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

    [Fact]
    public async Task Part_list_returns_the_asked_number_of_rows_and_counts_every_part()
    {
        var c = await app.SetupAdminAsync();
        var line = await Line(c, "Test Paging Line");
        foreach (var pn in new[] { "TP-1", "TP-2", "TP-3" }) await Part(c, line, pn);
        var list = await Json(await c.GetAsync($"/api/eng/parts?lineId={line}&take=2"));
        Assert.Equal(2, list.GetProperty("rows").GetArrayLength());
        Assert.Equal(3, list.GetProperty("counts").GetProperty("all").GetInt32());
        Assert.Equal(3, (await Json(await c.GetAsync($"/api/eng/parts?lineId={line}"))).GetProperty("rows").GetArrayLength());
    }

    [Fact]
    public async Task Product_lines_are_unique_ordered_and_keep_their_parts()
    {
        var c = await app.SetupAdminAsync();
        var a = await Line(c, "Test Line A");
        var b = await Line(c, "Test Line B");
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync("/api/eng/lines", new { name = "test line a", isHidden = false })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PutAsJsonAsync("/api/eng/lines/order", new { ids = new[] { b, a } })).StatusCode);
        await c.PutAsJsonAsync($"/api/eng/lines/{a}", new { name = "Test Line A", isHidden = true });
        var lines = await Json(await c.GetAsync("/api/eng/lines"));
        Assert.Equal("Test Line B", lines[0].GetProperty("name").GetString());
        Assert.True(lines[1].GetProperty("isHidden").GetBoolean());

        await Part(c, a, "TEST-001");
        Assert.Equal(HttpStatusCode.Conflict, (await c.DeleteAsync($"/api/eng/lines/{a}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"/api/eng/lines/{a}/delete-parts", new { confirm = "wrong" })).StatusCode);
        var del = await Json(await c.PostAsJsonAsync($"/api/eng/lines/{a}/delete-parts", new { confirm = "Test Line A" }));
        Assert.Equal(1, del.GetProperty("deleted").GetInt32());
    }

    [Fact]
    public async Task Parts_have_one_number_and_edits_need_permission()
    {
        var admin = await app.SetupAdminAsync();
        var line = await Line(admin, "Test Line");
        var id = await Part(admin, line, "TEST-100", "TEST-DWG-1");
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = " test-100 " })).StatusCode);
        var put = await admin.PutAsJsonAsync($"/api/eng/parts/{id}", new { productLineId = line, partNumber = "TEST-100", description = "Test edited", drawingNumber = "TEST-DWG-1", customer = "Test Customer", notes = (string?)null });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.Equal("Test Customer", (await Json(await admin.GetAsync($"/api/eng/parts/{id}"))).GetProperty("customer").GetString());

        var viewer = await UserWith(admin, "viewer@example.test", "engineering.view");
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync($"/api/eng/parts?lineId={line}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = "TEST-101" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.DeleteAsync($"/api/eng/parts/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync("/api/eng/links/preview", new { })).StatusCode);
    }

    [Fact]
    public async Task Parts_import_previews_first_keeps_values_as_written_and_never_links()
    {
        var c = await app.SetupAdminAsync();
        var line = await Line(c, "Test Line");
        await Part(c, line, "TEST-EXISTS");
        await ImportDrawings(c, "Released", ("Test D1.pdf", "TEST-D1", "B", Text("%PDF d1")));
        byte[] xlsx;
        using (var wb = new XLWorkbook())
        {
            var ws = wb.AddWorksheet("Parts");
            ws.Cell(1, 1).Value = "Test parts list (example only)";
            string[] head = ["Part Number", "Description", "Drawing Number", "Customer"];
            for (var i = 0; i < head.Length; i++) ws.Cell(2, i + 1).Value = head[i];
            object[][] rows = [["TEST-A1", "Test bracket", "test-d1 ", "Test Co"], ["TEST-A2", "Test cover", "TEST-D9", ""], ["TEST-EXISTS", "x", "", ""], ["TEST-A1", "dup", "", ""], ["", "no number", "", ""], ["0042", "Test leading zero", "", ""]];
            for (var r = 0; r < rows.Length; r++) for (var col = 0; col < 4; col++) ws.Cell(r + 3, col + 1).SetValue(rows[r][col].ToString());
            var ms = new MemoryStream(); wb.SaveAs(ms); xlsx = ms.ToArray();
        }
        var preview = await ImportParts(c, line, "Test Parts.xlsx", xlsx, confirm: false);
        Assert.False(preview.GetProperty("saved").GetBoolean());
        Assert.Equal("Drawing Number", preview.GetProperty("headers").GetProperty("drawingNumber").GetString());
        Assert.Equal(new[] { "add", "add", "skip", "skip", "invalid", "add" }, preview.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("outcome").GetString()));
        Assert.Equal(1, (await Json(await c.GetAsync($"/api/eng/parts?lineId={line}"))).GetProperty("counts").GetProperty("all").GetInt32());

        var saved = await ImportParts(c, line, "Test Parts.xlsx", xlsx, confirm: true);
        Assert.Equal(3, saved.GetProperty("added").GetInt32());
        var list = await Json(await c.GetAsync($"/api/eng/parts?lineId={line}"));
        var a1 = list.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("partNumber").GetString() == "TEST-A1");
        Assert.Equal("test-d1", a1.GetProperty("drawingNumber").GetString());
        Assert.Equal(JsonValueKind.Null, a1.GetProperty("drawing").ValueKind);
        Assert.Contains(list.GetProperty("rows").EnumerateArray(), r => r.GetProperty("partNumber").GetString() == "0042");
        Assert.Equal(0, list.GetProperty("counts").GetProperty("linked").GetInt32());
    }

    [Fact]
    public async Task Link_drawings_previews_matches_saves_only_on_confirm_and_never_touches_the_drawing()
    {
        var c = await app.SetupAdminAsync();
        var line = await Line(c, "Test Line");
        var imp = await ImportDrawings(c, "Released", ("Test Drawing 1 Rev B.pdf", "TEST-D1", "B", Text("%PDF drawing one")), ("Test D2.pdf", "TEST-D2", "", Text("%PDF two")));
        var d1 = imp.GetProperty("results")[0].GetProperty("id").GetGuid();
        var p1 = await Part(c, line, "TEST-P1", " test-d1");
        var p2 = await Part(c, line, "TEST-P2", "TEST-D404");
        await Part(c, line, "TEST-P3");
        var p4 = await Part(c, line, "TEST-P4", "TEST-D2");
        await c.PutAsJsonAsync($"/api/eng/parts/{p4}/link", new { drawingId = d1 });

        var preview = await Json(await c.PostAsJsonAsync("/api/eng/links/preview", new { productLineId = line }));
        Assert.Equal(p1, preview.GetProperty("matches").EnumerateArray().Single().GetProperty("partId").GetGuid());
        Assert.Equal(p2, preview.GetProperty("unmatched").EnumerateArray().Single().GetProperty("partId").GetGuid());
        Assert.Equal(1, preview.GetProperty("noDrawingNumber").GetInt32());
        var already = preview.GetProperty("alreadyLinked").EnumerateArray().Single();
        Assert.False(already.GetProperty("same").GetBoolean());
        Assert.Equal(0, (await Json(await c.GetAsync($"/api/eng/parts?lineId={line}&filter=linked"))).GetProperty("counts").GetProperty("linked").GetInt32() - 1);

        var apply = await Json(await c.PostAsJsonAsync("/api/eng/links/apply", new { pairs = new[] { new { partId = p1, drawingId = d1 }, new { partId = p2, drawingId = d1 } } }));
        Assert.Equal(1, apply.GetProperty("linked").GetInt32());
        Assert.Single(apply.GetProperty("skipped").EnumerateArray());

        var part = await Json(await c.GetAsync($"/api/eng/parts/{p1}"));
        Assert.Equal("drawing-number", part.GetProperty("drawing").GetProperty("method").GetString());
        var d = await Json(await c.GetAsync($"/api/eng/drawings/{d1}"));
        Assert.Equal("TEST-D1", d.GetProperty("drawingNumber").GetString());
        var rev = d.GetProperty("revisions").EnumerateArray().Single();
        Assert.Equal("B", rev.GetProperty("revision").GetString());
        Assert.Equal("Test Drawing 1 Rev B.pdf", rev.GetProperty("fileName").GetString());
        Assert.Equal("%PDF drawing one", await (await c.GetAsync($"/api/eng/drawings/revisions/{rev.GetProperty("id").GetGuid()}/file")).Content.ReadAsStringAsync());

        // Link parts from a drawing: same rule, scoped to that drawing.
        var p5 = await Part(c, line, "TEST-P5", "TEST-D1");
        var fromDrawing = await Json(await c.PostAsJsonAsync("/api/eng/links/preview", new { drawingId = d1 }));
        Assert.Equal(p5, fromDrawing.GetProperty("matches").EnumerateArray().Single().GetProperty("partId").GetGuid());
        Assert.Empty(fromDrawing.GetProperty("unmatched").EnumerateArray());
    }

    [Fact]
    public async Task Drawing_import_keeps_names_refuses_duplicates_and_needs_a_status()
    {
        var c = await app.SetupAdminAsync();
        var form = new MultipartFormDataContent { { new ByteArrayContent(Text("x")), "files", "Test.pdf" }, { new StringContent("TEST-X"), "numbers" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync("/api/eng/drawings/import", form)).StatusCode);
        var r = await ImportDrawings(c, "Draft", ("Test A.pdf", "TEST-A", "1", Text("a")), ("Test A copy.pdf", "test-a", "2", Text("b")), ("Test none.pdf", " ", "", Text("c")));
        Assert.Equal(new[] { "created", "conflict", "invalid" }, r.GetProperty("results").EnumerateArray().Select(x => x.GetProperty("outcome").GetString()));
        var list = await Json(await c.GetAsync("/api/eng/drawings"));
        Assert.Equal("Test A.pdf", list[0].GetProperty("fileName").GetString());
        Assert.Equal("Draft", list[0].GetProperty("status").GetString());
    }

    [Fact]
    public async Task Revisions_are_typed_by_the_engineer_and_check_out_and_markups_work()
    {
        var admin = await app.SetupAdminAsync();
        var id = (await ImportDrawings(admin, "Released", ("Test R.pdf", "TEST-R", "A", Text("rev a"))))
            .GetProperty("results")[0].GetProperty("id").GetGuid();

        MultipartFormDataContent Rev(string rev, string status, string note = "Test: radius changed", bool supersede = false) => new()
        {
            { new ByteArrayContent(Text("rev " + rev)), "file", "Test R new.pdf" }, { new StringContent(rev), "revision" }, { new StringContent(status), "status" },
            { new StringContent(note), "note" }, { new StringContent(supersede ? "true" : "false"), "supersede" },
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync($"/api/eng/drawings/{id}/revisions", Rev("", "Released"))).StatusCode);

        var eng = await UserWith(admin, "eng@example.test", "engineering.view", "drawings.edit", "drawings.revise");
        Assert.Equal(HttpStatusCode.OK, (await eng.PostAsync($"/api/eng/drawings/{id}/checkout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/eng/drawings/{id}/revisions", Rev("B", "Released"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await eng.PostAsync($"/api/eng/drawings/{id}/revisions", Rev("B", "Released", note: " "))).StatusCode); // a blank "what changed" still releases

        var d = await Json(await admin.GetAsync($"/api/eng/drawings/{id}"));
        Assert.Equal(JsonValueKind.Null, d.GetProperty("checkedOutById").ValueKind);
        var revs = d.GetProperty("revisions");
        Assert.Equal(new[] { "B", "A" }, revs.EnumerateArray().Select(r => r.GetProperty("revision").GetString()));
        Assert.Equal("Released", revs[1].GetProperty("status").GetString());
        var oldRev = revs[1].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await eng.PutAsJsonAsync($"/api/eng/drawings/{id}/revisions/{oldRev}/status", new { status = "Superseded" })).StatusCode);

        // A draft can be released with the note left blank. A note can still be saved, and releasing can supersede the earlier released ones.
        Assert.Equal(HttpStatusCode.OK, (await eng.PostAsync($"/api/eng/drawings/{id}/revisions", Rev("C", "Draft", note: ""))).StatusCode);
        var revC = (await Json(await admin.GetAsync($"/api/eng/drawings/{id}"))).GetProperty("revisions")[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await eng.PutAsJsonAsync($"/api/eng/drawings/{id}/revisions/{revC}/status", new { status = "Released" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await eng.PutAsJsonAsync($"/api/eng/drawings/{id}/revisions/{revC}/status", new { status = "Released", note = "Test: added chamfer", supersedeOlder = true })).StatusCode);
        var after = (await Json(await admin.GetAsync($"/api/eng/drawings/{id}"))).GetProperty("revisions");
        Assert.Equal(new[] { "Released", "Superseded", "Superseded" }, after.EnumerateArray().Select(r => r.GetProperty("status").GetString()));
        Assert.Equal("Test: added chamfer", after[0].GetProperty("note").GetString());
        // Going back and forth keeps the note; a later release doesn't ask again.
        Assert.Equal(HttpStatusCode.OK, (await eng.PutAsJsonAsync($"/api/eng/drawings/{id}/revisions/{revC}/status", new { status = "Released" })).StatusCode);
        // The first revision has nothing earlier, so it releases without a note even though later ones exist.
        Assert.Equal(HttpStatusCode.OK, (await eng.PutAsJsonAsync($"/api/eng/drawings/{id}/revisions/{oldRev}/status", new { status = "Released" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await eng.PutAsJsonAsync($"/api/eng/drawings/{id}/revisions/{oldRev}/status", new { status = "Superseded" })).StatusCode);

        var newRev = revs[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await eng.PostAsJsonAsync($"/api/eng/drawings/revisions/{newRev}/markups", new { page = 1, kind = "box", geometry = new[] { 0.1, 0.2, 1.5, 0.4 } })).StatusCode);
        var m = await eng.PostAsJsonAsync($"/api/eng/drawings/revisions/{newRev}/markups", new { page = 1, kind = "note", geometry = new[] { 0.5, 0.5 }, color = "#e0261b", text = "Test note: check radius" });
        Assert.Equal(HttpStatusCode.Created, m.StatusCode);
        var marks = await Json(await admin.GetAsync($"/api/eng/drawings/revisions/{newRev}/markups"));
        Assert.Equal("Test note: check radius", marks[0].GetProperty("text").GetString());
        Assert.Equal("rev B", await (await admin.GetAsync($"/api/eng/drawings/revisions/{newRev}/file")).Content.ReadAsStringAsync());

        var viewer = await UserWith(admin, "v@example.test", "engineering.view");
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync($"/api/eng/drawings/revisions/{newRev}/markups", new { page = 1, kind = "note", geometry = new[] { 0.5, 0.5 } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PutAsJsonAsync($"/api/eng/drawings/{id}", new { drawingNumber = "X" })).StatusCode);
    }

    [Fact]
    public async Task Work_instructions_go_through_review_and_a_revision_needs_approval_again()
    {
        var admin = await app.SetupAdminAsync();
        var form = new MultipartFormDataContent
        {
            { new StringContent("TEST-WI-001"), "number" }, { new StringContent("Test fixture setup"), "title" }, { new StringContent("A"), "revision" },
            { new ByteArrayContent(Text("wi a")), "file", "Test WI-001.docx" },
        };
        var created = await admin.PostAsync("/api/eng/wi", form);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await Json(created)).GetProperty("id").GetGuid();

        var editor = await UserWith(admin, "wi@example.test", "engineering.view", "wi.edit");
        Assert.Equal(HttpStatusCode.OK, (await editor.PostAsync($"/api/eng/wi/{id}/submit", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.PostAsJsonAsync($"/api/eng/wi/{id}/approve", new { password = "test-password-2", signature = "Test wi@example.test" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/eng/wi/{id}/reject", new { reason = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await admin.PostAsJsonAsync($"/api/eng/wi/{id}/approve", new { password = "wrong-password", signature = "Test Admin" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/eng/wi/{id}/approve", new { password = "test-password-1", signature = "Someone Else" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/eng/wi/{id}/approve", new { password = "test-password-1", signature = "test admin", meaning = "Approved for release" })).StatusCode);
        var w = await Json(await admin.GetAsync($"/api/eng/wi/{id}"));
        Assert.Equal("Released", w.GetProperty("status").GetString());
        Assert.Equal("Test Admin", w.GetProperty("approvedByName").GetString());
        Assert.Equal("test admin", w.GetProperty("approvalSignature").GetString());
        Assert.Equal("Approved for release", w.GetProperty("approvalMeaning").GetString());
        Assert.Equal("A", w.GetProperty("approvedRevision").GetString());

        var noNote = new MultipartFormDataContent { { new StringContent("B"), "revision" }, { new ByteArrayContent(Text("wi b")), "file", "Test WI-001 B.docx" } };
        Assert.Equal(HttpStatusCode.OK, (await editor.PostAsync($"/api/eng/wi/{id}/revisions", noNote)).StatusCode);
        w = await Json(await admin.GetAsync($"/api/eng/wi/{id}"));
        Assert.Equal("Draft", w.GetProperty("status").GetString());
        Assert.Equal(2, w.GetProperty("revisions").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, w.GetProperty("revisions")[0].GetProperty("note").ValueKind);
        var rev = new MultipartFormDataContent { { new StringContent("C"), "revision" }, { new StringContent("Test: new torque step"), "note" }, { new ByteArrayContent(Text("wi c")), "file", "Test WI-001 C.docx" } };
        Assert.Equal(HttpStatusCode.OK, (await editor.PostAsync($"/api/eng/wi/{id}/revisions", rev)).StatusCode);
        w = await Json(await admin.GetAsync($"/api/eng/wi/{id}"));
        Assert.Equal("Test: new torque step", w.GetProperty("revisions")[0].GetProperty("note").GetString());
        Assert.Equal(3, w.GetProperty("revisions").GetArrayLength());

        Assert.Equal(HttpStatusCode.OK, (await editor.PostAsync($"/api/eng/wi/{id}/archive", null)).StatusCode);
        Assert.Empty((await Json(await admin.GetAsync("/api/eng/wi"))).EnumerateArray());
        Assert.Equal("Draft", (await Json(await editor.PostAsync($"/api/eng/wi/{id}/restore", null))).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Search_finds_parts_drawings_and_work_instructions_and_export_lists_the_line()
    {
        var c = await app.SetupAdminAsync();
        var line = await Line(c, "Test Line");
        await Part(c, line, "TEST-SCAN-9", "TEST-D1");
        await ImportDrawings(c, "Released", ("Test D1.pdf", "TEST-D1", "A", Text("x")));
        var hits = await Json(await c.GetAsync("/api/search?q=TEST-SCAN-9"));
        Assert.True(hits[0].GetProperty("exact").GetBoolean());
        Assert.Equal("part", hits[0].GetProperty("kind").GetString());
        var dhits = await Json(await c.GetAsync("/api/search?q=TEST-D1"));
        Assert.Equal("drawing", dhits[0].GetProperty("kind").GetString());

        var csv = await (await c.GetAsync($"/api/eng/parts/export?lineId={line}")).Content.ReadAsStringAsync();
        Assert.Contains("Part number,Description,Drawing number", csv);
        Assert.Contains("TEST-SCAN-9,Test part,TEST-D1", csv);
    }

    [Fact]
    public async Task A_workbook_imports_tab_by_tab_into_lines_of_the_same_name_with_UPC_and_the_other_numbers()
    {
        var c = await app.SetupAdminAsync();
        var csa = await Line(c, "CSA");
        using var wb = new XLWorkbook();
        var t1 = wb.AddWorksheet("CSA");
        string[] h1 = ["Part Number", "UPC Code", "Drawing Number", "SENSEN #", "LINYI PN", "Application ", "Product"];
        for (var i = 0; i < h1.Length; i++) t1.Cell(1, i + 1).Value = h1[i];
        string[] r1 = ["TEST-CSA-1", "012345678905", "TEST-DWG-X", "TEST-SEN-1", "3.TY.BC.039", "Test application", "Strut"];
        for (var i = 0; i < r1.Length; i++) t1.Cell(2, i + 1).SetValue(r1[i]);
        t1.Cell(3, 1).Value = "/";
        var t2 = wb.AddWorksheet(" Test  Pumps ");
        string[] h2 = ["Part Number", "UPC Code", "Drawing Number", "SENSEN #", "OR #"];
        for (var i = 0; i < h2.Length; i++) t2.Cell(1, i + 1).Value = h2[i];
        string[] r2 = ["TEST-FP-1", "", "TEST-DWG-FP", "TEST-SEN-2", "/"];
        for (var i = 0; i < r2.Length; i++) t2.Cell(2, i + 1).SetValue(r2[i]);
        var hidden = wb.AddWorksheet("Test Hidden");
        hidden.Cell(1, 1).Value = "Part Number"; hidden.Cell(2, 1).Value = "TEST-HIDDEN-1";
        hidden.Visibility = XLWorksheetVisibility.Hidden;
        var ms = new MemoryStream(); wb.SaveAs(ms);

        async Task<JsonElement> Send(bool addLines, bool confirm)
        {
            var form = new MultipartFormDataContent
            {
                { new ByteArrayContent(ms.ToArray()), "file", "Test Part Master.xlsx" }, { new StringContent("true"), "allTabs" },
                { new StringContent(addLines ? "true" : "false"), "addLines" }, { new StringContent(confirm ? "true" : "false"), "confirm" },
            };
            var r = await c.PostAsync("/api/eng/parts/import", form);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            return await Json(r);
        }

        // Without adding lines, the tab with no line of its name is skipped and said so.
        var preview = await Send(false, false);
        var tabs = preview.GetProperty("tabs").EnumerateArray().ToList();
        Assert.Equal(2, tabs.Count); // the hidden tab isn't read
        Assert.Equal("CSA", tabs[0].GetProperty("line").GetString());
        Assert.Contains("Product", tabs[0].GetProperty("unused").EnumerateArray().Select(x => x.GetString()));
        Assert.Contains("No product line", tabs[1].GetProperty("skipped").GetString());
        var rows = preview.GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal("TEST-SEN-1", rows[0].GetProperty("drawingNumber").GetString()); // CSA: the SENSEN # is the drawing number
        Assert.Equal("invalid", rows[1].GetProperty("outcome").GetString()); // "/" is not a part number

        var saved = await Send(true, true);
        Assert.Equal(2, saved.GetProperty("added").GetInt32());
        Assert.Equal("Test Pumps", saved.GetProperty("newLines")[0].GetString());
        var lines = await Json(await c.GetAsync("/api/eng/lines"));
        var pumps = lines.EnumerateArray().First(l => l.GetProperty("name").GetString() == "Test Pumps").GetProperty("id").GetGuid();

        var csaParts = await Json(await c.GetAsync($"/api/eng/parts?lineId={csa}"));
        var p1 = await Json(await c.GetAsync($"/api/eng/parts/{csaParts.GetProperty("rows")[0].GetProperty("id").GetGuid()}"));
        Assert.Equal("TEST-CSA-1", p1.GetProperty("partNumber").GetString());
        Assert.Equal("012345678905", p1.GetProperty("upc").GetString());
        Assert.Equal("TEST-SEN-1", p1.GetProperty("drawingNumber").GetString());
        var nums = p1.GetProperty("numbers").EnumerateArray().ToDictionary(x => x.GetProperty("label").GetString()!, x => x.GetProperty("value").GetString());
        Assert.Equal("3.TY.BC.039", nums["LINYI PN"]);
        Assert.Equal("Test application", nums["Key Application"]);
        Assert.Equal(0, (await Json(await c.GetAsync($"/api/eng/parts/{p1.GetProperty("id").GetGuid()}"))).GetProperty("drawings").GetArrayLength()); // nothing linked

        // Other lines never use the SENSEN # as the drawing number; the OR # "/" is kept as written; a blank UPC stays blank.
        var fpRows = await Json(await c.GetAsync($"/api/eng/parts?lineId={pumps}"));
        var p2 = await Json(await c.GetAsync($"/api/eng/parts/{fpRows.GetProperty("rows")[0].GetProperty("id").GetGuid()}"));
        Assert.Equal("TEST-DWG-FP", p2.GetProperty("drawingNumber").GetString());
        Assert.Equal(JsonValueKind.Null, p2.GetProperty("upc").ValueKind);
        Assert.Equal("/", p2.GetProperty("numbers")[0].GetProperty("value").GetString());

        // The LINYI PN is found by search, and the export carries it.
        Assert.Equal(1, (await Json(await c.GetAsync($"/api/eng/parts?lineId={csa}&q=3.TY.BC"))).GetProperty("rows").GetArrayLength());
        var csv = await (await c.GetAsync($"/api/eng/parts/export?lineId={csa}")).Content.ReadAsStringAsync();
        Assert.Contains("LINYI PN", csv);
        Assert.Contains("3.TY.BC.039", csv);

        // Importing again adds nothing: parts already in the Part Master are left as they are.
        Assert.Equal(0, (await Send(true, true)).GetProperty("added").GetInt32());
    }

    [Fact]
    public async Task A_workbook_with_no_usable_tab_is_refused_with_the_reason_for_each_tab()
    {
        var c = await app.SetupAdminAsync();
        using var wb = new XLWorkbook();
        var t1 = wb.AddWorksheet("Test Shocks"); t1.Cell(1, 1).Value = "Name"; t1.Cell(2, 1).Value = "TEST-1";
        var ms = new MemoryStream(); wb.SaveAs(ms);
        foreach (var addLines in new[] { false, true })
        {
            var form = new MultipartFormDataContent
            {
                { new ByteArrayContent(ms.ToArray()), "file", "Test Parts.xlsx" }, { new StringContent("true"), "allTabs" },
                { new StringContent(addLines ? "true" : "false"), "addLines" }, { new StringContent("false"), "confirm" },
            };
            var r = await c.PostAsync("/api/eng/parts/import", form);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            var j = await Json(r);
            Assert.Contains("No tab could be imported", j.GetProperty("error").GetString());
            var tab = j.GetProperty("tabs")[0];
            Assert.Equal("Test Shocks", tab.GetProperty("tab").GetString());
            Assert.Contains(addLines ? "No Part number column" : "No product line is named", tab.GetProperty("skipped").GetString());
        }
    }

    [Fact]
    public async Task Customers_tag_parts_by_import_and_on_the_part_without_duplicating_parts()
    {
        var c = await app.SetupAdminAsync();
        var line = await Line(c, "Test CSA");
        async Task<Guid> Cust(string name) => (await Json(await c.PostAsJsonAsync("/api/eng/customers", new { name, isHidden = false }))).GetProperty("id").GetGuid();
        var a = await Cust("Test Retailer A"); var b = await Cust("Test Retailer B");
        async Task<JsonElement> Import(string csv, Guid? customer, bool confirm)
        {
            var form = new MultipartFormDataContent { { new ByteArrayContent(Text(csv)), "file", "Test Parts.csv" }, { new StringContent(line.ToString()), "lineId" }, { new StringContent(confirm ? "true" : "false"), "confirm" } };
            if (customer is { } cu) form.Add(new StringContent(cu.ToString()), "customerId");
            var r = await c.PostAsync("/api/eng/parts/import", form);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            return await Json(r);
        }

        Assert.Equal(2, (await Import("Part Number,Description\nTEST-C1,First\nTEST-C2,Second\n", a, true)).GetProperty("added").GetInt32());
        // the same part numbers for another customer: no new parts, the customer is added, nothing else changes
        var prev = await Import("Part Number,Description\nTEST-C1,Changed\nTEST-C3,Third\n", b, false);
        Assert.Equal("customer", prev.GetProperty("rows")[0].GetProperty("outcome").GetString());
        var saved = await Import("Part Number,Description\nTEST-C1,Changed\nTEST-C3,Third\n", b, true);
        Assert.Equal(1, saved.GetProperty("added").GetInt32());
        Assert.Equal(1, saved.GetProperty("customerAdds").GetInt32());

        var forB = await Json(await c.GetAsync($"/api/eng/parts?lineId={line}&customerId={b}"));
        Assert.Equal(new[] { "TEST-C1", "TEST-C3" }, forB.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("partNumber").GetString()!).ToArray());
        var forA = await Json(await c.GetAsync($"/api/eng/parts?lineId={line}&customerId={a}"));
        Assert.Equal(2, forA.GetProperty("rows").GetArrayLength());
        var c1 = forB.GetProperty("rows")[0];
        Assert.Equal("First", c1.GetProperty("description").GetString()); // not overwritten
        Assert.Equal("Test Retailer A, Test Retailer B", c1.GetProperty("customer").GetString());
        Assert.Equal(3, (await Json(await c.GetAsync($"/api/eng/parts?lineId={line}"))).GetProperty("rows").GetArrayLength());

        // importing again for a customer the part already has changes nothing
        Assert.Equal("skip", (await Import("Part Number\nTEST-C1\n", b, false)).GetProperty("rows")[0].GetProperty("outcome").GetString());

        // the part record shows and edits its customers
        var id = c1.GetProperty("id").GetGuid();
        var d = await Json(await c.GetAsync($"/api/eng/parts/{id}"));
        Assert.Equal(2, d.GetProperty("customers").GetArrayLength());
        Assert.True((await c.PutAsJsonAsync($"/api/eng/parts/{id}", new { productLineId = line, partNumber = "TEST-C1", description = "First", customerIds = new[] { b } })).IsSuccessStatusCode);
        d = await Json(await c.GetAsync($"/api/eng/parts/{id}"));
        Assert.Equal("Test Retailer B", d.GetProperty("customers").EnumerateArray().Single().GetProperty("name").GetString());
        Assert.Equal("Test Retailer B", d.GetProperty("customer").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync($"/api/eng/parts/{id}", new { productLineId = line, partNumber = "TEST-C1", customerIds = new[] { Guid.NewGuid() } })).StatusCode);

        // a Customer column in the sheet: a name on the list tags the part; a new name is added to the list (by someone who keeps the list)
        var col = await Import("Part Number,Customer\nTEST-C4,test retailer a\nTEST-C5,Test Retailer New\n", null, true);
        Assert.Contains("Test Retailer New", col.GetProperty("newCustomers").EnumerateArray().Select(x => x.GetString()));
        var custs = await Json(await c.GetAsync("/api/eng/customers"));
        Assert.Contains(custs.EnumerateArray(), x => x.GetProperty("name").GetString() == "Test Retailer New");
        Assert.Equal(2, custs.EnumerateArray().First(x => x.GetProperty("id").GetGuid() == a).GetProperty("parts").GetInt32()); // TEST-C2 and TEST-C4

        // renaming a customer renames it on its parts
        Assert.True((await c.PutAsJsonAsync($"/api/eng/customers/{b}", new { name = "Test Retailer Bee", isHidden = false })).IsSuccessStatusCode);
        Assert.Equal("Test Retailer Bee", (await Json(await c.GetAsync($"/api/eng/parts/{id}"))).GetProperty("customer").GetString());
    }

    [Fact]
    public async Task One_import_tags_each_part_with_the_customers_whose_numbers_are_filled_in()
    {
        var c = await app.SetupAdminAsync();
        var line = await Line(c, "Test CSA");
        var custs = await Json(await c.GetAsync("/api/eng/customers"));
        Guid Id(string name) => custs.EnumerateArray().First(x => x.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
        // the defaults on the list Shawn already has
        Assert.Equal(new[] { "orNumber" }, custs.EnumerateArray().First(x => x.GetProperty("name").GetString() == "O'Reilly Auto Parts").GetProperty("numberFields").EnumerateArray().Select(x => x.GetString()!).ToArray());
        Assert.Equal(new[] { "napaPn" }, custs.EnumerateArray().First(x => x.GetProperty("name").GetString() == "NAPA").GetProperty("numberFields").EnumerateArray().Select(x => x.GetString()!).ToArray());
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync($"/api/eng/customers/{Id("NAPA")}", new { name = "NAPA", isHidden = false, numberFields = new[] { "nope" } })).StatusCode);

        var csv = "Part Number,OREILLY PN,NAPA PN,Nissan VA #\nTEST-T1,TEST-OR1,TEST-NC1,TEST-NV1\nTEST-T2,/,,\nTEST-T3,,N/A,TEST-NV3\n";
        async Task<JsonElement> Import(bool confirm)
        {
            var form = new MultipartFormDataContent { { new ByteArrayContent(Text(csv)), "file", "Test Parts.csv" }, { new StringContent(line.ToString()), "lineId" }, { new StringContent(confirm ? "true" : "false"), "confirm" } };
            var r = await c.PostAsync("/api/eng/parts/import", form);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            return await Json(r);
        }
        var prev = await Import(false);
        var rows = prev.GetProperty("rows").EnumerateArray().ToList();
        string[] Tags(int i) => rows[i].GetProperty("customers").EnumerateArray().Select(x => x.GetString()!).OrderBy(x => x).ToArray();
        Assert.Equal(new[] { "NAPA", "O'Reilly Auto Parts" }, Tags(0));
        Assert.Empty(Tags(1)); // "/" and blanks don't tag
        Assert.Empty(Tags(2)); // N/A doesn't tag; Nissan isn't on the list
        var missing = prev.GetProperty("customersNotOnList").EnumerateArray().Single();
        Assert.Equal("Nissan", missing.GetProperty("name").GetString());
        Assert.Equal(2, missing.GetProperty("parts").GetInt32());
        Assert.Contains("isn't on the customer list", rows[2].GetProperty("message").GetString());
        Assert.Equal(3, (await Json(await c.GetAsync("/api/eng/customers"))).GetArrayLength()); // nothing added by itself

        // added from the preview, with its number field: the next preview tags it
        Assert.Equal(HttpStatusCode.Created, (await c.PostAsJsonAsync("/api/eng/customers", new { name = missing.GetProperty("name").GetString(), isHidden = false, numberFields = missing.GetProperty("fields").EnumerateArray().Select(x => x.GetString()).ToArray() })).StatusCode);
        var saved = await Import(true);
        Assert.Equal(0, saved.GetProperty("customersNotOnList").GetArrayLength());
        var counts = saved.GetProperty("customerTags").EnumerateArray().ToDictionary(x => x.GetProperty("customer").GetString()!, x => x.GetProperty("parts").GetInt32());
        Assert.Equal(1, counts["O'Reilly Auto Parts"]); Assert.Equal(1, counts["NAPA"]); Assert.Equal(2, counts["Nissan"]);
        var t1 = (await Json(await c.GetAsync($"/api/eng/parts?lineId={line}&q=TEST-T1"))).GetProperty("rows")[0];
        Assert.Equal("O'Reilly Auto Parts, NAPA, Nissan", t1.GetProperty("customer").GetString());

        // a part keeps its customers; another file only adds
        var id = t1.GetProperty("id").GetGuid();
        var az = Id("AutoZone");
        await c.PutAsJsonAsync($"/api/eng/parts/{id}", new { productLineId = line, partNumber = "TEST-T1", customerIds = new[] { az } });
        await Import(true);
        Assert.Equal(4, (await Json(await c.GetAsync($"/api/eng/parts/{id}"))).GetProperty("customers").GetArrayLength());
    }

    [Fact]
    public async Task The_NISSAN_PN_column_is_the_Nissan_number_and_a_new_Nissan_customer_gets_it_ticked()
    {
        var c = await app.SetupAdminAsync();
        var line = await Line(c, "Test CSA");
        // added in Admin > Customers with nothing ticked
        Assert.Equal(HttpStatusCode.Created, (await c.PostAsJsonAsync("/api/eng/customers", new { name = "Nissan", isHidden = false, numberFields = Array.Empty<string>() })).StatusCode);
        var nissan = (await Json(await c.GetAsync("/api/eng/customers"))).EnumerateArray().First(x => x.GetProperty("name").GetString() == "Nissan");
        Assert.Equal(new[] { "nissanVa" }, nissan.GetProperty("numberFields").EnumerateArray().Select(x => x.GetString()!).ToArray());

        var csv = "Part Number,OREILLY PN,NISSAN PN,NAPA CA PN,NAPA US PN,Drawing Number\nTEST-N1,TEST-OR1,TEST-NV1,,,\nTEST-N2,TEST-OR2,/,TEST-NC2,TEST-NU2,\n,,TEST-NV3,,,TEST-D3\n,,,TEST-NC4,,TEST-D4\n";
        var form = new MultipartFormDataContent { { new ByteArrayContent(Text(csv)), "file", "Test Parts.csv" }, { new StringContent(line.ToString()), "lineId" }, { new StringContent("true"), "confirm" } };
        var r = await c.PostAsync("/api/eng/parts/import", form);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var j = await Json(r);
        Assert.DoesNotContain("NISSAN PN", j.GetProperty("unused").EnumerateArray().Select(x => x.GetString()));
        var rows = j.GetProperty("rows").EnumerateArray().ToList();
        Assert.Contains("Nissan", rows[0].GetProperty("customers").EnumerateArray().Select(x => x.GetString()));
        Assert.DoesNotContain("Nissan", rows[1].GetProperty("customers").EnumerateArray().Select(x => x.GetString()));
        Assert.DoesNotContain("NAPA CA PN", j.GetProperty("unused").EnumerateArray().Select(x => x.GetString()));
        Assert.DoesNotContain("NAPA US PN", j.GetProperty("unused").EnumerateArray().Select(x => x.GetString()));
        // NAPA US and NAPA CA are their own customers: offered from the preview, not tagged to plain NAPA
        Assert.DoesNotContain("NAPA", rows[1].GetProperty("customers").EnumerateArray().Select(x => x.GetString()));
        var offers = j.GetProperty("customersNotOnList").EnumerateArray().ToDictionary(x => x.GetProperty("name").GetString()!, x => x.GetProperty("fields").EnumerateArray().Select(f => f.GetString()!).ToArray());
        Assert.Equal(new[] { "napaUs" }, offers["NAPA US"]); Assert.Equal(new[] { "napaCa" }, offers["NAPA CA"]);
        // a blank Part Number with a Nissan number: the Nissan number is the part number, tagged Nissan, drawing kept
        Assert.Equal("add", rows[2].GetProperty("outcome").GetString());
        Assert.Equal("TEST-NV3", rows[2].GetProperty("partNumber").GetString());
        Assert.Equal("TEST-D3", rows[2].GetProperty("drawingNumber").GetString());
        Assert.Contains("Nissan", rows[2].GetProperty("customers").EnumerateArray().Select(x => x.GetString()));
        // no other column stands in for the part number
        Assert.Equal("invalid", rows[3].GetProperty("outcome").GetString());
        var p3 = (await Json(await c.GetAsync($"/api/eng/parts?lineId={line}&q=TEST-NV3"))).GetProperty("rows").EnumerateArray().Single();
        Assert.Equal("TEST-D3", p3.GetProperty("drawingNumber").GetString());
        Assert.Equal("Nissan", p3.GetProperty("customer").GetString());
        var p = (await Json(await c.GetAsync($"/api/eng/parts?lineId={line}&q=TEST-N1"))).GetProperty("rows")[0];
        var full = await Json(await c.GetAsync($"/api/eng/parts/{p.GetProperty("id").GetGuid()}"));
        Assert.Contains(full.GetProperty("numbers").EnumerateArray(), n => n.GetProperty("key").GetString() == "nissanVa" && n.GetProperty("value").GetString() == "TEST-NV1");
    }

    [Fact]
    public async Task Brands_are_kept_by_Admin_and_tag_parts_by_import_box_column_and_part_record()
    {
        var c = await app.SetupAdminAsync();
        var line = await Line(c, "Test Struts");
        Assert.Equal(0, (await Json(await c.GetAsync("/api/eng/brands"))).GetArrayLength()); // none made up
        var r0 = await c.PostAsJsonAsync("/api/eng/brands", new { name = "TEST Brand A", isHidden = false });
        Assert.Equal(HttpStatusCode.Created, r0.StatusCode);
        var a = (await Json(r0)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync("/api/eng/brands", new { name = "test brand a", isHidden = false })).StatusCode);

        // an existing part, then a file with the brand box and a Brand column
        var made = await c.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = "TEST-B0", description = (string?)null, drawingNumber = (string?)null, customer = (string?)null, notes = (string?)null });
        var b0 = (await Json(made)).GetProperty("id").GetGuid();
        var csv = "Part Number,Brand\nTEST-B0,\nTEST-B1,TEST Brand B\nTEST-B2,n/a\n";
        async Task<JsonElement> Import(bool confirm)
        {
            var form = new MultipartFormDataContent { { new ByteArrayContent(Text(csv)), "file", "Test Brands.csv" }, { new StringContent(line.ToString()), "lineId" }, { new StringContent(a.ToString()), "brandId" }, { new StringContent(confirm ? "true" : "false"), "confirm" } };
            var r = await c.PostAsync("/api/eng/parts/import", form);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            return await Json(r);
        }
        var prev = await Import(false);
        var rows = prev.GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal("customer", rows[0].GetProperty("outcome").GetString());
        Assert.Contains("brand TEST Brand A", rows[0].GetProperty("message").GetString());
        Assert.Equal(new[] { "TEST Brand A", "TEST Brand B" }, rows[1].GetProperty("brands").EnumerateArray().Select(x => x.GetString()!).OrderBy(x => x).ToArray());
        Assert.Equal(new[] { "TEST Brand A" }, rows[2].GetProperty("brands").EnumerateArray().Select(x => x.GetString()!).ToArray());
        Assert.Equal("TEST Brand B", prev.GetProperty("newBrands").EnumerateArray().Single().GetString());
        Assert.Equal(1, (await Json(await c.GetAsync("/api/eng/brands"))).GetArrayLength()); // the preview adds nothing

        var saved = await Import(true);
        Assert.Equal(2, saved.GetProperty("added").GetInt32());
        var brands = await Json(await c.GetAsync("/api/eng/brands"));
        Assert.Equal(2, brands.GetArrayLength());
        Assert.Equal(3, brands.EnumerateArray().First(x => x.GetProperty("id").GetGuid() == a).GetProperty("parts").GetInt32());
        var list = await Json(await c.GetAsync($"/api/eng/parts?lineId={line}&brandId={a}"));
        Assert.Equal(3, list.GetProperty("counts").GetProperty("all").GetInt32());
        var bB = brands.EnumerateArray().First(x => x.GetProperty("name").GetString() == "TEST Brand B").GetProperty("id").GetGuid();
        Assert.Equal("TEST-B1", (await Json(await c.GetAsync($"/api/eng/parts?brandId={bB}"))).GetProperty("rows").EnumerateArray().Single().GetProperty("partNumber").GetString());
        // a second run adds nothing more
        Assert.Equal(0, (await Import(false)).GetProperty("brandTags").GetArrayLength());

        // the part record edits brands
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/eng/parts/{b0}", new { productLineId = line, partNumber = "TEST-B0", brandIds = new[] { bB } })).StatusCode);
        var full = await Json(await c.GetAsync($"/api/eng/parts/{b0}"));
        Assert.Equal("TEST Brand B", full.GetProperty("brands").EnumerateArray().Single().GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync($"/api/eng/parts/{b0}", new { productLineId = line, partNumber = "TEST-B0", brandIds = new[] { Guid.NewGuid() } })).StatusCode);
        // removing a brand from the list leaves the parts
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/eng/brands/{bB}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/api/eng/parts/{b0}")).StatusCode);
    }
}
