using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Torqd.Tests;

/// <summary>Work instruction folders. Moving one never changes its number, title, status, revision or file.</summary>
[Collection("db")]
public class WorkInstructionFolderTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;
    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    static async Task<Guid> Folder(HttpClient c, string name, Guid? parent = null)
    {
        var r = await c.PostAsJsonAsync("/api/eng/wi/folders", new { name, parentId = parent });
        r.EnsureSuccessStatusCode();
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    static async Task<Guid> Add(HttpClient c, string number, string title = "Title", string revision = "A", string file = "keep-me.pdf", Guid? folder = null)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(number), "number" }, { new StringContent(title), "title" }, { new StringContent(revision), "revision" },
            { new ByteArrayContent(Encoding.UTF8.GetBytes("bytes-" + number)), "file", file },
        };
        if (folder is { } f) form.Add(new StringContent(f.ToString()), "folderId");
        var r = await c.PostAsync("/api/eng/wi", form);
        r.EnsureSuccessStatusCode();
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Folder_names_are_kept_exactly_and_the_same_name_is_only_refused_in_the_same_parent()
    {
        var admin = await app.SetupAdminAsync();
        var tst = await Folder(admin, "TST _Work_Instructions");
        var rpn = await Folder(admin, "RPN_Work_Instructions");
        var methods = await Folder(admin, "Test_Methods");
        var nested = await Folder(admin, "Batch", tst);
        var again = await Folder(admin, "Batch", rpn);
        Assert.NotEqual(nested, again);

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/eng/wi/folders", new { name = "tst _work_instructions" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/eng/wi/folders", new { name = "Nowhere", parentId = Guid.NewGuid() })).StatusCode);

        var list = (await Json(await admin.GetAsync("/api/eng/wi/folders"))).EnumerateArray().ToList();
        Assert.Equal("TST _Work_Instructions", list.Single(f => f.GetProperty("id").GetGuid() == tst).GetProperty("name").GetString());
        Assert.Equal("RPN_Work_Instructions", list.Single(f => f.GetProperty("id").GetGuid() == rpn).GetProperty("name").GetString());
        Assert.Equal("Test_Methods", list.Single(f => f.GetProperty("id").GetGuid() == methods).GetProperty("name").GetString());
        Assert.Equal(tst, list.Single(f => f.GetProperty("id").GetGuid() == nested).GetProperty("parentId").GetGuid());
        Assert.Equal(JsonValueKind.Null, list.Single(f => f.GetProperty("id").GetGuid() == tst).GetProperty("parentId").ValueKind);

        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/eng/wi/folders/{tst}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/eng/wi/folders/{nested}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/eng/wi/folders/{tst}")).StatusCode);
    }

    [Fact]
    public async Task Moving_into_a_folder_changes_only_the_folder()
    {
        var admin = await app.SetupAdminAsync();
        var id = await Add(admin, "WI-KEEP-1", "Keep this title", "C", "WI-KEEP-1.docx");
        var before = await Json(await admin.GetAsync($"/api/eng/wi/{id}"));
        var folder = await Folder(admin, "TST _Work_Instructions");

        var moved = await admin.PostAsJsonAsync("/api/eng/wi/move", new { workInstructionIds = new[] { id }, folderId = folder });
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);

        var after = await Json(await admin.GetAsync($"/api/eng/wi/{id}"));
        Assert.Equal(before.GetProperty("number").GetString(), after.GetProperty("number").GetString());
        Assert.Equal(before.GetProperty("title").GetString(), after.GetProperty("title").GetString());
        Assert.Equal(before.GetProperty("status").GetString(), after.GetProperty("status").GetString());
        Assert.Equal("C", after.GetProperty("revisions")[0].GetProperty("revision").GetString());
        Assert.Equal("WI-KEEP-1.docx", after.GetProperty("revisions")[0].GetProperty("fileName").GetString());
        Assert.Equal("bytes-WI-KEEP-1", await (await admin.GetAsync($"/api/eng/wi/revisions/{after.GetProperty("revisions")[0].GetProperty("id").GetGuid()}/file")).Content.ReadAsStringAsync());

        var inFolder = (await Json(await admin.GetAsync($"/api/eng/wi?folderId={folder}"))).EnumerateArray().ToList();
        Assert.Equal(id, Assert.Single(inFolder).GetProperty("id").GetGuid());
        Assert.Empty((await Json(await admin.GetAsync("/api/eng/wi?unfiled=true"))).EnumerateArray());
        // The old list, with no folder argument, still includes it.
        Assert.Contains((await Json(await admin.GetAsync("/api/eng/wi"))).EnumerateArray(), w => w.GetProperty("id").GetGuid() == id);

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/eng/wi/move", new { workInstructionIds = new[] { id }, folderId = (Guid?)null })).StatusCode);
        Assert.Equal(id, Assert.Single((await Json(await admin.GetAsync("/api/eng/wi?unfiled=true"))).EnumerateArray()).GetProperty("id").GetGuid());
        var back = await Json(await admin.GetAsync($"/api/eng/wi/{id}"));
        Assert.Equal("WI-KEEP-1", back.GetProperty("number").GetString());
        Assert.Equal("Keep this title", back.GetProperty("title").GetString());
        Assert.Equal("Draft", back.GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_work_instruction_with_no_folder_stays_on_the_unfiled_list()
    {
        var admin = await app.SetupAdminAsync();
        var loose = await Add(admin, "WI-LOOSE");
        var folder = await Folder(admin, "Test_Methods");
        var filed = await Add(admin, "WI-FILED", folder: folder);

        var top = (await Json(await admin.GetAsync("/api/eng/wi?unfiled=true"))).EnumerateArray().Select(w => w.GetProperty("id").GetGuid()).ToArray();
        Assert.Equal([loose], top);
        var inside = (await Json(await admin.GetAsync($"/api/eng/wi?folderId={folder}"))).EnumerateArray().Select(w => w.GetProperty("id").GetGuid()).ToArray();
        Assert.Equal([filed], inside);
        Assert.Equal("WI-FILED", (await Json(await admin.GetAsync($"/api/eng/wi/{filed}"))).GetProperty("number").GetString());
    }

    [Fact]
    public async Task Folder_count_includes_work_instructions_in_subfolders_and_the_list_stays_that_folder_only()
    {
        var admin = await app.SetupAdminAsync();
        var family = await Folder(admin, "TST _Work_Instructions");
        var all = await Folder(admin, "All", family);
        var leaf = await Folder(admin, "Batch", all);
        await Add(admin, "WI-LEAF-1", folder: leaf);
        await Add(admin, "WI-LEAF-2", folder: leaf);
        await Add(admin, "WI-TOP", folder: family);

        var list = (await Json(await admin.GetAsync("/api/eng/wi/folders"))).EnumerateArray().ToList();
        int CountOf(Guid id) => list.Single(f => f.GetProperty("id").GetGuid() == id).GetProperty("workInstructions").GetInt32();
        Assert.Equal(3, CountOf(family));
        Assert.Equal(2, CountOf(all));
        Assert.Equal(2, CountOf(leaf));
        Assert.Equal(1, (await Json(await admin.GetAsync($"/api/eng/wi?folderId={family}"))).GetArrayLength());
        Assert.Equal(0, (await Json(await admin.GetAsync($"/api/eng/wi?folderId={all}"))).GetArrayLength());
        Assert.Equal(2, (await Json(await admin.GetAsync($"/api/eng/wi?folderId={leaf}"))).GetArrayLength());
    }

    [Fact]
    public async Task Import_can_land_in_a_folder_and_still_names_the_draft_from_the_file()
    {
        var admin = await app.SetupAdminAsync();
        var folder = await Folder(admin, "RPN_Work_Instructions");
        var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(Encoding.UTF8.GetBytes("rpn")), "file", "RPN-100 Sample.pdf" },
            { new StringContent(folder.ToString()), "folderId" },
        };
        var created = await Json(await admin.PostAsync("/api/eng/wi/import", form));
        Assert.Equal("created", created.GetProperty("outcome").GetString());
        var row = Assert.Single((await Json(await admin.GetAsync($"/api/eng/wi?folderId={folder}"))).EnumerateArray());
        Assert.Equal("RPN-100 Sample", row.GetProperty("number").GetString());
        Assert.Equal("RPN-100 Sample", row.GetProperty("title").GetString());
        Assert.Equal("", row.GetProperty("revision").GetString());
        Assert.Equal("Draft", row.GetProperty("status").GetString());
        Assert.Equal("RPN-100 Sample.pdf", row.GetProperty("fileName").GetString());

        var again = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes("x")), "file", "RPN-100 Sample.docx" } };
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync("/api/eng/wi/import", again)).StatusCode);
        Assert.Equal("RPN-100 Sample", (await Json(await admin.GetAsync($"/api/eng/wi/{row.GetProperty("id").GetGuid()}"))).GetProperty("number").GetString());

        var loose = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes("t")), "file", "TM-200 Method.pdf" } };
        (await admin.PostAsync("/api/eng/wi/import", loose)).EnsureSuccessStatusCode();
        Assert.Equal("TM-200 Method", Assert.Single((await Json(await admin.GetAsync("/api/eng/wi?unfiled=true"))).EnumerateArray()).GetProperty("number").GetString());
    }

    [Fact]
    public async Task Someone_who_cannot_edit_work_instructions_cannot_make_or_use_a_folder()
    {
        var admin = await app.SetupAdminAsync();
        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test viewer", permissions = new[] { "engineering.view" } }));
        (await admin.PostAsJsonAsync("/api/users", new { displayName = "Test viewer", email = "wi-view@example.test", isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" })).EnsureSuccessStatusCode();
        var viewer = app.Client();
        (await viewer.PostAsJsonAsync("/api/auth/login", new { email = "wi-view@example.test", password = "test-password-2" })).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync("/api/eng/wi/folders", new { name = "Nope" })).StatusCode);
        var folder = await Folder(admin, "Test_Methods");
        var id = await Add(admin, "WI-VIEW");
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync("/api/eng/wi/move", new { workInstructionIds = new[] { id }, folderId = folder })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/eng/wi/folders")).StatusCode);
        var still = await Json(await admin.GetAsync($"/api/eng/wi/{id}"));
        Assert.Equal("WI-VIEW", still.GetProperty("number").GetString());
        Assert.Empty((await Json(await admin.GetAsync($"/api/eng/wi?folderId={folder}"))).EnumerateArray());
    }
}
