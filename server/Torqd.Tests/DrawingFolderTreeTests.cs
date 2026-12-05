using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Torqd.Tests;

[Collection("db")]
public class DrawingFolderTreeTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;
    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    static async Task<Guid> Folder(HttpClient c, string name, Guid? parent = null)
    {
        var r = await c.PostAsJsonAsync("/api/eng/drawings/folders", new { name, parentId = parent });
        r.EnsureSuccessStatusCode();
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    static async Task<Guid[]> Import(HttpClient c, Guid? folder, params string[] numbers)
    {
        var form = new MultipartFormDataContent { { new StringContent("Released"), "status" } };
        if (folder is { } f) form.Add(new StringContent(f.ToString()), "folderId");
        foreach (var n in numbers) { form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(n)), "files", $"{n}.pdf"); form.Add(new StringContent(n), "numbers"); form.Add(new StringContent(""), "revisions"); }
        var res = await Json(await c.PostAsync("/api/eng/drawings/import", form));
        return res.GetProperty("results").EnumerateArray().Where(x => x.GetProperty("outcome").GetString() == "created").Select(x => x.GetProperty("id").GetGuid()).ToArray();
    }

    [Fact]
    public async Task Drawing_folders_nest_and_the_same_name_is_allowed_in_different_parents_only()
    {
        var admin = await app.SetupAdminAsync();
        var family = await Folder(admin, "Test Fuel Pump Drawings");
        var all = await Folder(admin, "All", family);
        var other = await Folder(admin, "Test Shocks");
        var all2 = await Folder(admin, "All", other); // same name, different parent: allowed
        Assert.NotEqual(all, all2);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/eng/drawings/folders", new { name = "all", parentId = family })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/eng/drawings/folders", new { name = "Nowhere", parentId = Guid.NewGuid() })).StatusCode);

        var list = (await Json(await admin.GetAsync("/api/eng/drawings/folders"))).EnumerateArray().ToList();
        Assert.Equal(family, list.Single(f => f.GetProperty("id").GetGuid() == all).GetProperty("parentId").GetGuid());
        Assert.Equal(JsonValueKind.Null, list.Single(f => f.GetProperty("id").GetGuid() == family).GetProperty("parentId").ValueKind);

        // a folder with folders inside can't be deleted until they are moved or deleted
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/eng/drawings/folders/{family}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/eng/drawings/folders/{all}")).StatusCode);
    }

    [Fact]
    public async Task Same_drawing_number_can_sit_in_two_folders_and_link_preview_does_not_crash()
    {
        var admin = await app.SetupAdminAsync();
        var a = await Folder(admin, "Test Folder A");
        var b = await Folder(admin, "Test Folder B");
        Assert.Single(await Import(admin, a, "TEST-DUP-1"));

        // the interactive import still reports a taken number (unchanged behaviour)
        var form = new MultipartFormDataContent { { new StringContent("Released"), "status" }, { new StringContent(b.ToString()), "folderId" } };
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("x")), "files", "TEST-DUP-1.pdf");
        form.Add(new StringContent("TEST-DUP-1"), "numbers");
        var res = await Json(await admin.PostAsync("/api/eng/drawings/import", form));
        Assert.Equal("conflict", res.GetProperty("results")[0].GetProperty("outcome").GetString());

        // a second record with the same number in another folder, as the bulk folder import makes them
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Torqd.Api.Data.TorqdDb>();
            var d = new Torqd.Api.Domain.Drawing { DrawingNumber = "TEST-DUP-1", NumberKey = "TEST-DUP-1", FolderId = b };
            d.Revisions.Add(new Torqd.Api.Domain.DrawingRevision { Seq = 1, Revision = "", Status = "Released", FileName = "TEST-DUP-1.pdf", StorageKey = Guid.NewGuid().ToString("N") });
            db.Drawings.Add(d);
            await db.SaveChangesAsync();
        }
        var preview = await admin.PostAsJsonAsync("/api/eng/links/preview", new { });
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
    }

    [Fact]
    public async Task Folder_count_includes_drawings_in_subfolders_and_the_list_stays_that_folder_only()
    {
        var admin = await app.SetupAdminAsync();
        var family = await Folder(admin, "Test Lift Support Drawings");
        var all = await Folder(admin, "All", family);
        var leaf = await Folder(admin, "Batch", all);
        await Import(admin, leaf, "TEST-LS-1", "TEST-LS-2");
        await Import(admin, family, "TEST-LS-TOP");

        var list = (await Json(await admin.GetAsync("/api/eng/drawings/folders"))).EnumerateArray().ToList();
        int CountOf(Guid id) => list.Single(f => f.GetProperty("id").GetGuid() == id).GetProperty("drawings").GetInt32();
        Assert.Equal(3, CountOf(family));
        Assert.Equal(2, CountOf(all));
        Assert.Equal(2, CountOf(leaf));

        // the drawings list still shows only the drawings sitting in that folder, not the ones in folders inside it
        Assert.Equal(1, (await Json(await admin.GetAsync($"/api/eng/drawings?folderId={family}"))).GetArrayLength());
        Assert.Equal(0, (await Json(await admin.GetAsync($"/api/eng/drawings?folderId={all}"))).GetArrayLength());
        Assert.Equal(2, (await Json(await admin.GetAsync($"/api/eng/drawings?folderId={leaf}"))).GetArrayLength());
    }
}
