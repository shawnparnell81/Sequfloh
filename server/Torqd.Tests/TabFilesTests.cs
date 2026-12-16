using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Torqd.Tests;

[Collection("db")]
public class TabFilesTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    async Task<HttpClient> UserWith(HttpClient admin, string email, params string[] perms)
    {
        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test " + email, permissions = perms }));
        (await admin.PostAsJsonAsync("/api/users", new { displayName = "Test " + email, email, isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" })).EnsureSuccessStatusCode();
        var c = app.Client();
        (await c.PostAsJsonAsync("/api/auth/login", new { email, password = "test-password-2" })).EnsureSuccessStatusCode();
        return c;
    }

    static MultipartFormDataContent Upload(params (string path, string text)[] files)
    {
        var form = new MultipartFormDataContent();
        foreach (var (path, text) in files)
        {
            form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(text)), "files", Path.GetFileName(path));
            form.Add(new StringContent(path), "paths");
        }
        return form;
    }

    [Fact]
    public async Task Any_signed_in_person_can_upload_a_folder_onto_a_tab_and_only_delete_files_needs_permission()
    {
        var admin = await app.SetupAdminAsync();
        var user = await UserWith(admin, "tab.docs@example.test", "ncr.view");

        Assert.Equal(HttpStatusCode.NotFound, (await user.PostAsync("/api/files/tabs/not-a-tab/upload", Upload(("a.txt", "a")))).StatusCode);

        var up = await user.PostAsync("/api/files/tabs/ncr/upload", Upload(("a.txt", "one"), ("Pack/note.txt", "two")));
        Assert.Equal(HttpStatusCode.OK, up.StatusCode);
        var results = (await Json(up)).GetProperty("results").EnumerateArray().ToList();
        Assert.Equal(2, results.Count);
        Assert.All(results, r => Assert.Equal("created", r.GetProperty("outcome").GetString()));

        var again = await user.PostAsync("/api/files/tabs/ncr/upload", Upload(("a.txt", "changed")));
        Assert.Equal("conflict", (await Json(again)).GetProperty("results")[0].GetProperty("outcome").GetString());

        var list = await Json(await user.GetAsync("/api/files/tabs/ncr"));
        Assert.Equal("Tab documents / NCR", list.GetProperty("place").GetString());
        var files = list.GetProperty("files").EnumerateArray().ToList();
        Assert.Contains(files, f => f.GetProperty("path").GetString() == "a.txt");
        Assert.Contains(files, f => f.GetProperty("path").GetString() == "Pack/note.txt");
        var id = files.Single(f => f.GetProperty("path").GetString() == "a.txt").GetProperty("id").GetGuid();
        Assert.Equal("one", await user.GetStringAsync($"/api/files/tabs/ncr/files/{id}/content"));

        Assert.Equal(HttpStatusCode.Forbidden, (await user.DeleteAsync($"/api/files/{id}")).StatusCode);
        Assert.Equal("one", await user.GetStringAsync($"/api/files/tabs/ncr/files/{id}/content"));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/files/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await user.GetAsync($"/api/files/tabs/ncr/files/{id}/content")).StatusCode);

        var browse = await Json(await admin.GetAsync("/api/files/browse"));
        var root = browse.GetProperty("folders").EnumerateArray().Single(f => f.GetProperty("name").GetString() == "Tab documents");
        var inside = await Json(await admin.GetAsync($"/api/files/browse?folderId={root.GetProperty("id").GetGuid()}"));
        Assert.Contains(inside.GetProperty("folders").EnumerateArray(), f => f.GetProperty("name").GetString() == "NCR");
    }
}
