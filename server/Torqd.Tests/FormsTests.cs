using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Torqd.Tests;

[Collection("db")]
public class FormsTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    static async Task<HttpResponseMessage> AddBlank(HttpClient c, string title, string kind, string file, string body = "a,b\n1,2\n")
    {
        var up = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes(body)), "file", file }, { new StringContent(title), "title" }, { new StringContent(kind), "kind" }, { new StringContent("Test Quality"), "category" } };
        return await c.PostAsync("/api/forms", up);
    }

    static async Task<Guid> Blank(HttpClient c, string title, string kind, string file, string body = "a,b\n1,2\n")
    {
        var r = await AddBlank(c, title, kind, file, body);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    static MultipartFormDataContent Upload(string text, string name) => new() { { new ByteArrayContent(Encoding.UTF8.GetBytes(text)), "file", name } };

    [Fact]
    public async Task A_development_blank_has_its_own_filter_and_can_be_assigned_to_a_product_line()
    {
        var c = await app.SetupAdminAsync();
        var dev = await Blank(c, "Test Development Document", "development", "Test Development Document.xlsx");
        await Blank(c, "Test General Form", "general", "Test General Form.csv");
        var only = await Json(await c.GetAsync("/api/forms?kind=development"));
        Assert.Equal("Test Development Document", only.EnumerateArray().Single().GetProperty("title").GetString());
        Assert.Equal(2, (await Json(await c.GetAsync("/api/forms"))).GetArrayLength());
        var line = (await Json(await c.PostAsJsonAsync("/api/eng/lines", new { name = "Test Line", isHidden = false }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/forms/assignments", new { productLineId = line, templateId = dev })).StatusCode);
        var assigned = await Json(await c.GetAsync("/api/forms/assignments"));
        Assert.Equal(dev, assigned[0].GetProperty("forms")[0].GetProperty("id").GetGuid());
        Assert.Equal("development", assigned[0].GetProperty("forms")[0].GetProperty("kind").GetString());
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/forms/{dev}", new { title = "Test Development Document", kind = "validation", category = (string?)null, description = (string?)null, isRetired = false })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/forms/{dev}", new { title = "Test Development Document", kind = "development", category = (string?)null, description = (string?)null, isRetired = false })).StatusCode);
        var ncr = await Blank(c, "Test Salt Spray Report", "salt-spray", "Test Salt Spray Report.csv");
        var sup = await Blank(c, "Test Supplier Comparison", "supplier", "Test Supplier Comparison.csv");
        Assert.Equal(HttpStatusCode.Created, (await c.PostAsJsonAsync($"/api/forms/{dev}/fill", new { workOrderId = (Guid?)null, reference = "Test Dev 1" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await c.PostAsJsonAsync($"/api/forms/{ncr}/fill", new { workOrderId = (Guid?)null, reference = "Test Salt 1" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await c.PostAsJsonAsync($"/api/forms/{sup}/fill", new { workOrderId = (Guid?)null, reference = "Test Supplier 1" })).StatusCode);
        Assert.Equal("Test Dev 1", (await Json(await c.GetAsync("/api/forms/filled?kind=development"))).EnumerateArray().Single().GetProperty("reference").GetString());
        Assert.Equal("Test Supplier 1", (await Json(await c.GetAsync("/api/forms/filled?kind=supplier"))).EnumerateArray().Single().GetProperty("reference").GetString());
        Assert.Equal("Test Salt 1", (await Json(await c.GetAsync("/api/forms/filled?kind=salt-spray"))).EnumerateArray().Single().GetProperty("reference").GetString());
        Assert.Equal(0, (await Json(await c.GetAsync("/api/forms/filled?kind=validation"))).GetArrayLength());
        Assert.Equal(3, (await Json(await c.GetAsync("/api/forms/filled?kind="))).GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, (await AddBlank(c, "Test Old Kind", "ncr", "Test Old Kind.csv")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/forms/assignments", new { productLineId = line, templateId = ncr })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync($"/api/forms/{dev}", new { title = "Test Development Document", kind = "dev", category = (string?)null, description = (string?)null, isRetired = false })).StatusCode);
    }

    [Fact]
    public async Task Filling_copies_the_blank_saves_it_alongside_and_reuse_submit_and_sign_off_work()
    {
        var c = await app.SetupAdminAsync();
        var t = await Blank(c, "Test Receiving Check", "general", "QF-12 Receiving Check.csv");
        Assert.Equal(HttpStatusCode.Conflict, (await AddBlank(c, "test receiving check", "general", "Other.csv")).StatusCode);

        var fill = await c.PostAsJsonAsync($"/api/forms/{t}/fill", new { workOrderId = (Guid?)null, reference = "Test Lot 7" });
        Assert.Equal(HttpStatusCode.Created, fill.StatusCode);
        var f1 = (await Json(fill)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/forms/filled/{f1}/version", Upload("a,b\n7,7\n", "x.csv"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync($"/api/forms/filled/{f1}/version", Upload("x", "x.xlsx"))).StatusCode);

        // The blank is untouched and keeps its version; the filled copy keeps the blank's exact name.
        var detail = await Json(await c.GetAsync($"/api/forms/{t}"));
        Assert.Equal(1, detail.GetProperty("template").GetProperty("version").GetInt32());
        Assert.Equal("a,b\n1,2\n", await c.GetStringAsync($"/api/forms/{t}/content"));
        var filled = detail.GetProperty("filled");
        Assert.Equal(1, filled.GetArrayLength());
        Assert.Equal("QF-12 Receiving Check.csv", filled[0].GetProperty("fileName").GetString());
        Assert.Equal(2, filled[0].GetProperty("version").GetInt32());

        // Copy to reuse starts a new Draft with the filled contents.
        var copy = await Json(await c.PostAsJsonAsync($"/api/forms/filled/{f1}/copy", new { workOrderId = (Guid?)null, reference = "Test Lot 8" }));
        var f2 = copy.GetProperty("id").GetGuid();
        Assert.Equal("a,b\n7,7\n", await c.GetStringAsync($"/api/forms/filled/{f2}/content"));
        var f2d = await Json(await c.GetAsync($"/api/forms/filled/{f2}"));
        Assert.Equal(f1, f2d.GetProperty("copiedFrom").GetProperty("id").GetGuid());
        Assert.Equal("Draft", f2d.GetProperty("filled").GetProperty("status").GetString());

        // Sign-off needs a submitted form; submitted and signed forms are locked until reopened.
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync($"/api/forms/filled/{f1}/signoff", new { note = (string?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/forms/filled/{f1}/submit", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsync($"/api/forms/filled/{f1}/version", Upload("z", "x.csv"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/forms/filled/{f1}/signoff", new { note = "Test ok" })).StatusCode);
        var signed = await Json(await c.GetAsync($"/api/forms/filled/{f1}"));
        Assert.Equal("Signed off", signed.GetProperty("filled").GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/forms/filled/{f1}/reopen", null)).StatusCode);

        // A blank with filled copies can be retired, not deleted. Deleting a filled form removes it.
        Assert.Equal(HttpStatusCode.Conflict, (await c.DeleteAsync($"/api/forms/{t}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/forms/filled/{f2}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/forms/filled/{f2}")).StatusCode);

        // Forms never show in the File Explorer.
        var root = await Json(await c.GetAsync("/api/files/browse"));
        Assert.Equal(0, root.GetProperty("files").GetArrayLength());

        // New versions of the blank keep the extension; filled copies remember the version they started from.
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/forms/{t}/version", Upload("a,b,c\n", "anything.csv"))).StatusCode);
        var f3 = (await Json(await c.PostAsJsonAsync($"/api/forms/{t}/fill", new { workOrderId = (Guid?)null, reference = (string?)null }))).GetProperty("id").GetGuid();
        Assert.Equal(2, (await Json(await c.GetAsync($"/api/forms/filled/{f3}"))).GetProperty("filled").GetProperty("templateVersion").GetInt32());
        Assert.Equal(1, (await Json(await c.GetAsync($"/api/forms/filled/{f1}"))).GetProperty("filled").GetProperty("templateVersion").GetInt32());
    }

    [Fact]
    public async Task Product_line_assignments_are_made_by_people_and_only_for_validation_FAI_and_development_forms()
    {
        var c = await app.SetupAdminAsync();
        var line = (await Json(await c.PostAsJsonAsync("/api/eng/lines", new { name = "Test Line", isHidden = false }))).GetProperty("id").GetGuid();
        var fai = await Blank(c, "Test FAI Form", "fai", "Test FAI.csv");
        var gen = await Blank(c, "Test General Form", "general", "Test General.csv");
        var dev = await Blank(c, "Test Development Form", "development", "Test Development.csv");

        // Adding forms assigns nothing on its own.
        var map = await Json(await c.GetAsync("/api/forms/assignments"));
        Assert.Equal(0, map[0].GetProperty("forms").GetArrayLength());

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/forms/assignments", new { productLineId = line, templateId = gen })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/forms/assignments", new { productLineId = line, templateId = fai })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/forms/assignments", new { productLineId = line, templateId = dev })).StatusCode);
        map = await Json(await c.GetAsync("/api/forms/assignments"));
        var ids = map[0].GetProperty("forms").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToHashSet();
        Assert.Contains(fai, ids);
        Assert.Contains(dev, ids);
        Assert.Equal(2, ids.Count);

        // Can't quietly turn an assigned form into a general one.
        Assert.Equal(HttpStatusCode.Conflict, (await c.PutAsJsonAsync($"/api/forms/{fai}", new { title = "Test FAI Form", kind = "general", category = (string?)null, description = (string?)null, isRetired = false })).StatusCode);

        // Only people with the assign permission can change assignments.
        var role = await Json(await c.PostAsJsonAsync("/api/roles", new { name = "Test Viewer", permissions = new[] { "forms.view", "forms.fill" } }));
        await c.PostAsJsonAsync("/api/users", new { displayName = "Test Viewer", email = "viewer@example.test", isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" });
        var v = app.Client();
        await v.PostAsJsonAsync("/api/auth/login", new { email = "viewer@example.test", password = "test-password-2" });
        Assert.Equal(HttpStatusCode.Forbidden, (await v.DeleteAsync($"/api/forms/assignments/{line}/{fai}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await AddBlank(v, "Test Nope", "general", "Nope.csv")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/forms/assignments/{line}/{fai}")).StatusCode);
    }

    [Fact]
    public async Task Form_packages_export_and_import_with_names_untouched()
    {
        var c = await app.SetupAdminAsync();
        var a = await Blank(c, "Test Pack A", "validation", "Same Name.csv", "A\n");
        await Blank(c, "Test Pack B", "general", "Same Name.csv", "B\n"); // two blanks may share a file name
        var zip = await c.GetByteArrayAsync("/api/forms/export");
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/forms/{a}")).StatusCode);

        MultipartFormDataContent Pack(bool confirm) => new() { { new ByteArrayContent(zip), "file", "forms-package.zip" }, { new StringContent(confirm ? "true" : "false"), "confirm" } };
        var preview = await Json(await c.PostAsync("/api/forms/import", Pack(false)));
        var items = preview.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal("new", items.Single(i => i.GetProperty("title").GetString() == "Test Pack A").GetProperty("outcome").GetString());
        Assert.Equal("skip", items.Single(i => i.GetProperty("title").GetString() == "Test Pack B").GetProperty("outcome").GetString());
        Assert.Equal(1, (await Json(await c.GetAsync("/api/forms"))).GetArrayLength()); // preview saved nothing

        var done = await Json(await c.PostAsync("/api/forms/import", Pack(true)));
        Assert.Equal(1, done.GetProperty("created").GetInt32());
        var list = (await Json(await c.GetAsync("/api/forms"))).EnumerateArray().ToList();
        var back = list.Single(x => x.GetProperty("title").GetString() == "Test Pack A");
        Assert.Equal("validation", back.GetProperty("kind").GetString());
        Assert.Equal("Same Name.csv", back.GetProperty("fileName").GetString());
        Assert.Equal("A\n", await c.GetStringAsync($"/api/forms/{back.GetProperty("id").GetGuid()}/content"));
    }
    [Fact]
    public async Task Saving_a_filled_form_reference_is_refused_when_someone_else_saved_since_it_was_opened()
    {
        var c = await app.SetupAdminAsync();
        var t = await Blank(c, "Test Stale Ref", "general", "Test Stale Ref.csv");
        var fill = await Json(await c.PostAsJsonAsync($"/api/forms/{t}/fill", new { workOrderId = (Guid?)null, reference = "First" }));
        var id = fill.GetProperty("id").GetGuid();
        var opened = await Json(await c.GetAsync($"/api/forms/filled/{id}"));
        var t0 = opened.GetProperty("filled").GetProperty("updatedAt").GetString();

        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/forms/filled/{id}", new { reference = "Second", updatedAt = t0 })).StatusCode);
        var stale = await c.PutAsJsonAsync($"/api/forms/filled/{id}", new { reference = "Third", updatedAt = t0 });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal("Someone saved this form since you opened it. Reload to see their changes.", (await Json(stale)).GetProperty("error").GetString());
        Assert.Equal("Second", (await Json(await c.GetAsync($"/api/forms/filled/{id}"))).GetProperty("filled").GetProperty("reference").GetString());
    }

    [Fact]
    public async Task A_person_can_type_any_file_name_when_filling_and_saving_and_the_extension_is_kept()
    {
        var c = await app.SetupAdminAsync();
        var t = await Blank(c, "Test Validation Sheet", "validation", "FRM-VAL-001 Validation.xlsx", "a,b\n1,2\n");

        // Illegal characters are refused; existing files are not renamed.
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"/api/forms/{t}/fill", new { workOrderId = (Guid?)null, reference = (string?)null, fileName = "WO:VAL" })).StatusCode);
        var list = await Json(await c.GetAsync($"/api/forms/{t}"));
        Assert.Equal("FRM-VAL-001 Validation.xlsx", list.GetProperty("template").GetProperty("fileName").GetString());
        Assert.Equal(0, list.GetProperty("filled").GetArrayLength());

        var fill = await c.PostAsJsonAsync($"/api/forms/{t}/fill", new { workOrderId = (Guid?)null, reference = "Test Lot", fileName = "WO-VAL-2026-001" });
        Assert.Equal(HttpStatusCode.Created, fill.StatusCode);
        var f1 = (await Json(fill)).GetProperty("id").GetGuid();
        var rec = await Json(await c.GetAsync($"/api/forms/filled/{f1}"));
        Assert.Equal("WO-VAL-2026-001.xlsx", rec.GetProperty("filled").GetProperty("fileName").GetString());
        var hist = await Json(await c.GetAsync($"/api/history?type=filled-form&id={f1}"));
        Assert.Contains(hist.EnumerateArray(), h => (h.GetProperty("summary").GetString() ?? "").Contains("WO-VAL-2026-001.xlsx"));

        // Leaving the name off still uses the blank's name, as before.
        var f2 = (await Json(await c.PostAsJsonAsync($"/api/forms/{t}/fill", new { workOrderId = (Guid?)null, reference = "Test Lot 2" }))).GetProperty("id").GetGuid();
        Assert.Equal("FRM-VAL-001 Validation.xlsx", (await Json(await c.GetAsync($"/api/forms/filled/{f2}"))).GetProperty("filled").GetProperty("fileName").GetString());

        var folder = (await Json(await c.PostAsJsonAsync("/api/files/folders", new { parentId = (Guid?)null, name = "Test Saved Forms" }))).GetProperty("id").GetGuid();
        // The same name already in the folder: new version or pick another folder (conflict), not a rename. Tried on a draft so the Files copy isn't locked.
        var first = await Json(await c.PostAsJsonAsync($"/api/forms/filled/{f2}/save-to-files", new { folderId = folder, fileName = "TRP-2026-001" }));
        Assert.Equal("TRP-2026-001.xlsx", first.GetProperty("fileName").GetString());
        var clash = await c.PostAsJsonAsync($"/api/forms/filled/{f2}/save-to-files", new { folderId = folder, fileName = "TRP-2026-001" });
        Assert.Equal(HttpStatusCode.Conflict, clash.StatusCode);
        var v2 = await Json(await c.PostAsJsonAsync($"/api/forms/filled/{f2}/save-to-files", new { folderId = folder, asNewVersion = true, fileName = "TRP-2026-001" }));
        Assert.Equal(2, v2.GetProperty("version").GetInt32());
        Assert.Equal("TRP-2026-001.xlsx", v2.GetProperty("fileName").GetString());

        // A locked form's Save to Files copy uses the typed name and stays locked.
        await c.PostAsync($"/api/forms/filled/{f1}/submit", null);
        var saved = await c.PostAsJsonAsync($"/api/forms/filled/{f1}/save-to-files", new { folderId = folder, fileName = "WO-VAL-2026-001-copy" });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var savedBody = await Json(saved);
        var savedFile = savedBody.GetProperty("fileId").GetGuid();
        Assert.Equal("WO-VAL-2026-001-copy.xlsx", savedBody.GetProperty("fileName").GetString());
        Assert.True((await Json(await c.GetAsync($"/api/files/{savedFile}"))).GetProperty("file").GetProperty("locked").GetBoolean());
        var fileHist = await Json(await c.GetAsync($"/api/history?type=file&id={savedFile}"));
        Assert.Contains(fileHist.EnumerateArray(), h => (h.GetProperty("summary").GetString() ?? "").Contains("WO-VAL-2026-001-copy.xlsx"));

        // Work order fill uses the typed name too; a second fill keeps the existing copy and does not rename it.
        var type = (await Json(await c.PostAsJsonAsync("/api/wo-types", new { name = "Test Validation", prefix = "TV", kind = "fai", color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();
        var wo = (await Json(await c.PostAsJsonAsync("/api/wo", new { typeId = type, title = "Test VAL", partId = (Guid?)null, customer = (string?)null, quantity = (int?)null, notes = (string?)null,
            signOffRequired = false, workInstructionId = (Guid?)null, validationFormId = t, parts = (object?)null }))).GetProperty("id").GetGuid();
        var wfill = await Json(await c.PostAsJsonAsync($"/api/wo/{wo}/validation/fill", new { fileName = "WO-VAL-2026-099" }));
        Assert.Equal("WO-VAL-2026-099.xlsx", wfill.GetProperty("fileName").GetString());
        var woHist = await Json(await c.GetAsync($"/api/history?type=work-order&id={wo}"));
        Assert.Contains(woHist.EnumerateArray(), h => (h.GetProperty("summary").GetString() ?? "").Contains("WO-VAL-2026-099.xlsx"));
        var again = await Json(await c.PostAsJsonAsync($"/api/wo/{wo}/validation/fill", new { fileName = "SHOULD-NOT-APPLY" }));
        Assert.False(again.GetProperty("created").GetBoolean());
        var woFile = await Json(await c.GetAsync($"/api/wo-files/{wfill.GetProperty("fileId").GetGuid()}"));
        Assert.Equal("WO-VAL-2026-099.xlsx", woFile.GetProperty("file").GetProperty("name").GetString());
    }
}
