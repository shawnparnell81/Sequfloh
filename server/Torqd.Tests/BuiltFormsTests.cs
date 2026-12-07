using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Torqd.Tests;

[Collection("db")]
public class BuiltFormsTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    internal static object Definition() => new
    {
        schemaVersion = 2,
        sections = new object[] { new { key = "sec_part", title = "Part identification", columns = 3 }, new { key = "sec_checks", title = "Checks", columns = 2 } },
        fields = new object[]
        {
            new { key = "lot", label = "Lot", type = "text", section = "sec_part", required = true },
            new { key = "length", label = "Length", type = "number", section = "sec_checks", min = 0 },
            new { key = "width", label = "Width", type = "number", section = "sec_checks" },
            new { key = "area", label = "Area", type = "calc", section = "sec_checks", formula = "length * width", decimals = 2 },
        },
        tables = new object[]
        {
            new { key = "dims", title = "Dimensions", section = "sec_checks", columns = new object[]
            {
                new { key = "feature", label = "Feature", type = "text" },
                new { key = "measured", label = "Measured", type = "number" },
            }, totals = new object[] { new { column = "measured", function = "sum" } } },
        },
        signatures = new object[] { new { key = "inspected_by", label = "Inspected by", role = "performed", meaning = "Inspection performed as recorded.", section = "sec_checks", order = 1 } },
    };

    internal static async Task<Guid> Released(HttpClient c, string title = "Test Final Check", string docId = "FRM-TST-901")
    {
        var r = await c.PostAsJsonAsync("/api/forms/built", new { title, documentId = docId, category = "Test Quality" });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var id = (await Json(r)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/forms/built/{id}/definition", new { definition = Definition() })).StatusCode);
        var rel = await c.PostAsJsonAsync($"/api/forms/built/{id}/release", new { rev = "A", changeDescription = "Initial release", password = "test-password-1" });
        Assert.Equal(HttpStatusCode.OK, rel.StatusCode);
        return id;
    }

    [Fact]
    public async Task A_built_form_is_released_filled_with_calculations_and_submitted()
    {
        var c = await app.SetupAdminAsync();
        var id = await Released(c);

        // A wrong password can't release.
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync($"/api/forms/built/{id}/release", new { rev = "B", changeDescription = "x", password = "nope-nope-1" })).StatusCode);
        // A bad formula is refused by the designer.
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync($"/api/forms/built/{id}/definition", new { definition = new { schemaVersion = 2, sections = new[] { new { key = "s", title = "S" } }, fields = new[] { new { key = "x", label = "X", type = "calc", section = "s", formula = "1 +" } } } })).StatusCode);

        var start = await c.PostAsJsonAsync($"/api/forms/built/{id}/entries", new { reference = "Test Lot 1" });
        Assert.Equal(HttpStatusCode.Created, start.StatusCode);
        var s = await Json(start);
        var eid = s.GetProperty("id").GetGuid();
        Assert.Equal($"FRM-TST-901-{DateTime.UtcNow.Year}-001", s.GetProperty("recordNo").GetString());

        // Submitting with a required field blank is refused.
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync($"/api/forms/built/entries/{eid}/submit", null)).StatusCode);

        var rows = JsonSerializer.Serialize(new[] { new { feature = "A", measured = "1.5" }, new { feature = "B", measured = "2" } });
        var saved = await c.PutAsJsonAsync($"/api/forms/built/entries/{eid}", new { values = new Dictionary<string, string?> { ["lot"] = "L1", ["length"] = "2.5", ["width"] = "4", ["dims"] = rows }, reference = "Test Lot 1" });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var d = await Json(saved);
        Assert.Equal("10.00", d.GetProperty("values").GetProperty("area").GetString());
        Assert.Equal("FRM-TST-901", d.GetProperty("header").GetProperty("documentId").GetString());
        Assert.Equal("A", d.GetProperty("header").GetProperty("rev").GetString());
        Assert.Equal("Test Admin", d.GetProperty("header").GetProperty("approvedBy").GetString());

        // Bad numbers are refused; nothing is guessed.
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync($"/api/forms/built/entries/{eid}", new { values = new Dictionary<string, string?> { ["length"] = "abc" } })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/forms/built/entries/{eid}/submit", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PutAsJsonAsync($"/api/forms/built/entries/{eid}", new { values = new Dictionary<string, string?> { ["lot"] = "L2" } })).StatusCode);
        var reopened = await Json(await c.PostAsync($"/api/forms/built/entries/{eid}/reopen", null));
        Assert.Equal("Draft", reopened.GetProperty("entry").GetProperty("status").GetString());

        // A design with records can't be deleted; a second record numbers on.
        Assert.Equal(HttpStatusCode.Conflict, (await c.DeleteAsync($"/api/forms/built/{id}")).StatusCode);
        var second = await Json(await c.PostAsJsonAsync($"/api/forms/built/{id}/entries", new { }));
        Assert.EndsWith("-002", second.GetProperty("recordNo").GetString());
    }

    [Fact]
    public async Task Files_attach_to_a_draft_record_and_are_removed_with_it()
    {
        var c = await app.SetupAdminAsync();
        var id = await Released(c);
        var eid = (await Json(await c.PostAsJsonAsync($"/api/forms/built/{id}/entries", new { }))).GetProperty("id").GetGuid();
        var up = new MultipartFormDataContent { { new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes("photo")), "file", "Test photo.png" } };
        var r = await c.PostAsync($"/api/forms/built/entries/{eid}/files", up);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var fid = (await Json(r)).GetProperty("id").GetGuid();
        Assert.Equal("photo", await c.GetStringAsync($"/api/forms/built/entries/{eid}/files/{fid}"));
        var d = await Json(await c.GetAsync($"/api/forms/built/entries/{eid}"));
        Assert.Equal("Test photo.png", d.GetProperty("files")[0].GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/forms/built/entries/{eid}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/forms/built/entries/{eid}/files/{fid}")).StatusCode);
    }

    [Fact]
    public async Task A_record_started_from_a_part_fills_only_what_TORQD_holds()
    {
        var c = await app.SetupAdminAsync();
        static async Task<Guid> Id(HttpResponseMessage r) { Assert.Equal(HttpStatusCode.Created, r.StatusCode); return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid(); }
        var line = await Id(await c.PostAsJsonAsync("/api/eng/lines", new { name = "Test CSA", description = (string?)null, isHidden = false }));
        var part = await Id(await c.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = "TEST-PN-1", description = "Test strut", drawingNumber = (string?)null, customer = "Test Customer", notes = (string?)null }));
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/eng/parts/{part}/assembly", new { values = new Dictionary<string, string?> { ["topNutPn"] = "TEST-NUT" } })).StatusCode);

        var r = await c.PostAsJsonAsync("/api/forms/built", new { title = "Test Prefill", documentId = "FRM-TST-902" });
        var id = (await Json(r)).GetProperty("id").GetGuid();
        var def = new
        {
            schemaVersion = 2,
            sections = new[] { new { key = "s", title = "Part" } },
            fields = new object[]
            {
                new { key = "pn", label = "Part number", type = "text", section = "s", prefill = "part.number" },
                new { key = "nut", label = "Top nut", type = "text", section = "s", prefill = "assembly.topNutPn" },
                new { key = "spring", label = "Spring", type = "text", section = "s", prefill = "assembly.springPn" },
                new { key = "wo", label = "Order", type = "text", section = "s", prefill = "wo.number" },
                new { key = "cust", label = "Customer", type = "customer", section = "s" },
                new { key = "qty", label = "Quantity", type = "number", section = "s", prefill = "part.number" },
            },
        };
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/forms/built/{id}/definition", new { definition = def })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/forms/built/{id}/release", new { rev = "A", changeDescription = "Initial release", password = "test-password-1" })).StatusCode);
        var eid = (await Json(await c.PostAsJsonAsync($"/api/forms/built/{id}/entries", new { partId = part }))).GetProperty("id").GetGuid();
        var v = (await Json(await c.GetAsync($"/api/forms/built/entries/{eid}"))).GetProperty("values");
        Assert.Equal("TEST-PN-1", v.GetProperty("pn").GetString());
        Assert.Equal("TEST-NUT", v.GetProperty("nut").GetString());
        Assert.Equal("Test Customer", v.GetProperty("cust").GetString());
        Assert.False(v.TryGetProperty("spring", out _));
        Assert.False(v.TryGetProperty("wo", out _));
        Assert.False(v.TryGetProperty("qty", out _));
        // The part itself is untouched.
        Assert.Equal("TEST-PN-1", (await Json(await c.GetAsync($"/api/eng/parts/{part}"))).GetProperty("partNumber").GetString());
    }

    [Fact]
    public async Task Signing_needs_the_password_and_name_and_signs_off_when_every_line_is_signed()
    {
        var c = await app.SetupAdminAsync();
        var id = await Released(c);
        var eid = (await Json(await c.PostAsJsonAsync($"/api/forms/built/{id}/entries", new { }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/forms/built/entries/{eid}", new { values = new Dictionary<string, string?> { ["lot"] = "L9" } })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync($"/api/forms/built/entries/{eid}/sign", new { blockKey = "inspected_by", password = "test-password-1", signature = "Test Admin" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/forms/built/entries/{eid}/submit", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync($"/api/forms/built/entries/{eid}/sign", new { blockKey = "inspected_by", password = "wrong-pass-1", signature = "Test Admin" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"/api/forms/built/entries/{eid}/sign", new { blockKey = "inspected_by", password = "test-password-1", signature = "Someone Else" })).StatusCode);
        var ok = await c.PostAsJsonAsync($"/api/forms/built/entries/{eid}/sign", new { blockKey = "inspected_by", password = "test-password-1", signature = "test admin" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var d = await Json(ok);
        Assert.Equal("Signed off", d.GetProperty("entry").GetProperty("status").GetString());
        var sg = d.GetProperty("signatures")[0];
        Assert.Equal("Test Admin", sg.GetProperty("signedByName").GetString());
        Assert.Equal("Inspection performed as recorded.", sg.GetProperty("meaning").GetString());
        // Reopening clears the signature.
        var re = await Json(await c.PostAsync($"/api/forms/built/entries/{eid}/reopen", null));
        Assert.Equal(0, re.GetProperty("signatures").GetArrayLength());
    }

    [Fact]
    public async Task A_record_and_a_forms_records_download_as_Excel()
    {
        var c = await app.SetupAdminAsync();
        var id = await Released(c);
        var eid = (await Json(await c.PostAsJsonAsync($"/api/forms/built/{id}/entries", new { }))).GetProperty("id").GetGuid();
        var rows = JsonSerializer.Serialize(new[] { new { feature = "A", measured = "1.5" } });
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/forms/built/entries/{eid}", new { values = new Dictionary<string, string?> { ["lot"] = "L1", ["length"] = "2", ["width"] = "3", ["dims"] = rows } })).StatusCode);
        var one = await c.GetAsync($"/api/forms/built/entries/{eid}/xlsx");
        Assert.Equal(HttpStatusCode.OK, one.StatusCode);
        using (var wb = new ClosedXML.Excel.XLWorkbook(await one.Content.ReadAsStreamAsync()))
        {
            var ws = wb.Worksheet("Record");
            Assert.Equal("Document ID:", ws.Cell(1, 1).GetString());
            Assert.Equal("FRM-TST-901", ws.Cell(1, 2).GetString());
            Assert.Equal("mm/dd/yyyy", ws.Cell(4, 2).Style.DateFormat.Format);
            Assert.Equal(1.5, wb.Worksheet("Dimensions").Cell(2, 2).GetDouble());
        }
        var all = await c.GetAsync($"/api/forms/built/{id}/xlsx");
        using var wb2 = new ClosedXML.Excel.XLWorkbook(await all.Content.ReadAsStreamAsync());
        Assert.Equal("Area", wb2.Worksheet("Records").Cell(1, 11).GetString());
        Assert.Equal(6, wb2.Worksheet("Records").Cell(2, 11).GetDouble());
    }

    [Fact]
    public async Task A_form_without_required_signature_lines_is_signed_off_once_by_the_person_who_did_the_work()
    {
        var c = await app.SetupAdminAsync();
        // A form with required lines keeps them: the completion sign-off isn't offered there.
        var withLines = await Released(c);
        var e1 = (await Json(await c.PostAsJsonAsync($"/api/forms/built/{withLines}/entries", new { }))).GetProperty("id").GetGuid();
        await c.PutAsJsonAsync($"/api/forms/built/entries/{e1}", new { values = new Dictionary<string, string?> { ["lot"] = "L8" } });
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/forms/built/entries/{e1}/submit", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"/api/forms/built/entries/{e1}/sign", new { blockKey = "__completed", password = "test-password-1", signature = "Test Admin" })).StatusCode);

        // A form with no signature lines: a person with the fill permission signs it off as completed.
        var r = await c.PostAsJsonAsync("/api/forms/built", new { title = "Test No Lines", documentId = "FRM-TST-903" });
        var id = (await Json(r)).GetProperty("id").GetGuid();
        var def = new { schemaVersion = 2, sections = new[] { new { key = "s", title = "Work", columns = 2 } }, fields = new[] { new { key = "lot", label = "Lot", type = "text", section = "s" } } };
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/forms/built/{id}/definition", new { definition = def })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/forms/built/{id}/release", new { rev = "A", changeDescription = "Initial release", password = "test-password-1" })).StatusCode);

        var role = await Json(await c.PostAsJsonAsync("/api/roles", new { name = "Test fill only", permissions = new[] { "forms.view", "forms.fill" } }));
        await c.PostAsJsonAsync("/api/users", new { displayName = "Test Tech", email = "tech.fill@example.test", isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" });
        var tech = app.Client();
        await tech.PostAsJsonAsync("/api/auth/login", new { email = "tech.fill@example.test", password = "test-password-2" });

        var eid = (await Json(await tech.PostAsJsonAsync($"/api/forms/built/{id}/entries", new { }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await tech.PutAsJsonAsync($"/api/forms/built/entries/{eid}", new { values = new Dictionary<string, string?> { ["lot"] = "L1" } })).StatusCode);
        var sub = await Json(await tech.PostAsync($"/api/forms/built/entries/{eid}/submit", null));
        Assert.Equal("Submitted", sub.GetProperty("entry").GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await tech.PostAsJsonAsync($"/api/forms/built/entries/{eid}/sign", new { blockKey = "__completed", password = "wrong-pass-1", signature = "Test Tech" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await tech.PostAsJsonAsync($"/api/forms/built/entries/{eid}/sign", new { blockKey = "__completed", password = "test-password-2", signature = "Someone Else" })).StatusCode);
        var ok = await tech.PostAsJsonAsync($"/api/forms/built/entries/{eid}/sign", new { blockKey = "__completed", password = "test-password-2", signature = "Test Tech" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var d = await Json(ok);
        Assert.Equal("Signed off", d.GetProperty("entry").GetProperty("status").GetString());
        var sg = d.GetProperty("signatures")[0];
        Assert.Equal("Completed by", sg.GetProperty("label").GetString());
        Assert.Equal("Completed", sg.GetProperty("meaning").GetString());
        Assert.Equal("Test Tech", sg.GetProperty("signedByName").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await tech.PostAsJsonAsync($"/api/forms/built/entries/{eid}/sign", new { blockKey = "__completed", password = "test-password-2", signature = "Test Tech" })).StatusCode);
    }
    [Fact]
    public async Task Saving_a_built_record_is_refused_when_someone_else_saved_since_it_was_opened()
    {
        var c = await app.SetupAdminAsync();
        var id = await Released(c);
        var start = await Json(await c.PostAsJsonAsync($"/api/forms/built/{id}/entries", new { reference = "Test Lot 1" }));
        var eid = start.GetProperty("id").GetGuid();
        var opened = await Json(await c.GetAsync($"/api/forms/built/entries/{eid}"));
        var t0 = opened.GetProperty("entry").GetProperty("updatedAt").GetString();

        var first = await c.PutAsJsonAsync($"/api/forms/built/entries/{eid}", new { values = new Dictionary<string, string?> { ["lot"] = "L1" }, reference = "A", updatedAt = t0 });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var stale = await c.PutAsJsonAsync($"/api/forms/built/entries/{eid}", new { values = new Dictionary<string, string?> { ["lot"] = "L2" }, reference = "B", updatedAt = t0 });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal("Someone saved this form since you opened it. Reload to see their changes.", (await Json(stale)).GetProperty("error").GetString());

        var still = await Json(await c.GetAsync($"/api/forms/built/entries/{eid}"));
        Assert.Equal("L1", still.GetProperty("values").GetProperty("lot").GetString());
        Assert.Equal("A", still.GetProperty("entry").GetProperty("reference").GetString());
        var t1 = still.GetProperty("entry").GetProperty("updatedAt").GetString();
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/forms/built/entries/{eid}", new { values = new Dictionary<string, string?> { ["lot"] = "L3" }, reference = "C", updatedAt = t1 })).StatusCode);
    }
}
