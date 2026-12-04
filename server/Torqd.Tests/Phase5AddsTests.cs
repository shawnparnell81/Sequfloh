using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Torqd.Tests;

[Collection("db")]
public class Phase5AddsTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;
    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    static async Task<Guid> Order(HttpClient c, Guid type, string title) =>
        (await Json(await c.PostAsJsonAsync("/api/wo", new { typeId = type, title, partId = (Guid?)null, customer = (string?)null, quantity = (int?)null, notes = (string?)null,
            signOffRequired = false, workInstructionId = (Guid?)null, validationFormId = (Guid?)null, parts = (object?)null }))).GetProperty("id").GetGuid();

    [Fact]
    public async Task An_order_with_time_logged_can_be_cancelled_but_not_deleted()
    {
        var c = await app.SetupAdminAsync();
        var type = (await Json(await c.PostAsJsonAsync("/api/wo-types", new { name = "Test Std", prefix = "TS", kind = "standard", color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();
        var timed = await Order(c, type, "Test timed order");
        var empty = await Order(c, type, "Test empty order");
        Assert.False((await Json(await c.GetAsync($"/api/wo/{timed}"))).GetProperty("card").GetProperty("hasTime").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/wo/{timed}/start", null)).StatusCode);
        await Task.Delay(1100);
        Assert.True((await Json(await c.GetAsync($"/api/wo/{timed}"))).GetProperty("card").GetProperty("hasTime").GetBoolean());

        var del = await c.DeleteAsync($"/api/wo/{timed}");
        Assert.Equal(HttpStatusCode.Conflict, del.StatusCode);
        Assert.Contains("Cancel it instead", await del.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/wo/{timed}/cancel", new { reason = "Test cancel" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.DeleteAsync($"/api/wo/{timed}")).StatusCode);
        var entries = await Json(await c.GetAsync($"/api/time/entries?workOrderId={timed}&from=2000-01-01&to=2100-01-01"));
        Assert.Equal(1, entries.GetArrayLength()); // the time stays counted
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/wo/{empty}")).StatusCode);
    }

    [Fact]
    public async Task Sign_in_uses_a_browser_session_cookie_only()
    {
        await app.SetupAdminAsync();
        var raw = app.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { HandleCookies = false });
        raw.DefaultRequestHeaders.Add("X-Torqd", "1");
        var r = await raw.PostAsJsonAsync("/api/auth/login", new { email = "test.admin@example.test", password = "test-password-1", rememberMe = true });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var cookie = r.Headers.GetValues("Set-Cookie").Single(h => h.StartsWith("torqd.auth="));
        Assert.DoesNotContain("expires=", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("max-age=", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Admin_sets_how_long_open_tabs_come_back_default_30_minutes()
    {
        var c = await app.SetupAdminAsync();
        Assert.Equal(30, (await Json(await c.GetAsync("/api/config"))).GetProperty("tabRestoreMinutes").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/admin/signin-settings", new { tabRestoreMinutes = 5000 })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync("/api/admin/signin-settings", new { tabRestoreMinutes = 45 })).StatusCode);
        Assert.Equal(45, (await Json(await c.GetAsync("/api/config"))).GetProperty("tabRestoreMinutes").GetInt32());

        var role = await Json(await c.PostAsJsonAsync("/api/roles", new { name = "Test Floor", permissions = new[] { "wo.view" } }));
        await c.PostAsJsonAsync("/api/users", new { displayName = "Test Floor", email = "floor@example.test", isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" });
        var f = app.Client();
        await f.PostAsJsonAsync("/api/auth/login", new { email = "floor@example.test", password = "test-password-2" });
        Assert.Equal(HttpStatusCode.Forbidden, (await f.PutAsJsonAsync("/api/admin/signin-settings", new { tabRestoreMinutes = 1 })).StatusCode);
        Assert.Equal(45, (await Json(await f.GetAsync("/api/config"))).GetProperty("tabRestoreMinutes").GetInt32());
    }

    [Fact]
    public async Task A_completed_form_saves_into_the_folder_picked_and_the_order_keeps_its_link()
    {
        var c = await app.SetupAdminAsync();
        var up = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes("a,b\n1,2\n")), "file", "Test FAI Sheet.csv" }, { new StringContent("Test FAI Sheet"), "title" }, { new StringContent("fai"), "kind" } };
        var blank = (await Json(await c.PostAsync("/api/forms", up))).GetProperty("id").GetGuid();
        var type = (await Json(await c.PostAsJsonAsync("/api/wo-types", new { name = "Test FAI", prefix = "TF", kind = "fai", color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();
        var wo = (await Json(await c.PostAsJsonAsync("/api/wo", new { typeId = type, title = "Test FAI", partId = (Guid?)null, customer = (string?)null, quantity = (int?)null, notes = (string?)null,
            signOffRequired = false, workInstructionId = (Guid?)null, validationFormId = blank, parts = (object?)null }))).GetProperty("id").GetGuid();
        var fill = await Json(await c.PostAsync($"/api/wo/{wo}/validation/fill", null));
        var filledId = fill.GetProperty("filledId").GetGuid();
        var orderFile = fill.GetProperty("fileId").GetGuid();
        await c.PostAsync($"/api/forms/filled/{filledId}/submit", null);

        var folder = (await Json(await c.PostAsJsonAsync("/api/files/folders", new { parentId = (Guid?)null, name = "Test Completed FAI" }))).GetProperty("id").GetGuid();
        var saved = await c.PostAsJsonAsync($"/api/forms/filled/{filledId}/save-to-files", new { folderId = folder });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var savedFile = (await Json(saved)).GetProperty("fileId").GetGuid();
        var browse = await Json(await c.GetAsync($"/api/files/browse?folderId={folder}"));
        Assert.Equal("Test FAI Sheet.csv", browse.GetProperty("files")[0].GetProperty("name").GetString()); // exact name
        Assert.Equal("a,b\n1,2\n", await c.GetStringAsync($"/api/files/{savedFile}/download"));

        // Saving again to the same folder asks first; it can go in as a new version of that file.
        var again = await c.PostAsJsonAsync($"/api/forms/filled/{filledId}/save-to-files", new { folderId = folder });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.True((await Json(again)).GetProperty("conflict").GetBoolean());
        var v2 = await Json(await c.PostAsJsonAsync($"/api/forms/filled/{filledId}/save-to-files", new { folderId = folder, asNewVersion = true }));
        Assert.Equal(2, v2.GetProperty("version").GetInt32());

        // The order still links its own filled copy; the record shows where it was saved.
        var d = await Json(await c.GetAsync($"/api/wo/{wo}"));
        Assert.Equal(orderFile, d.GetProperty("filledForm").GetProperty("id").GetGuid());
        var rec = await Json(await c.GetAsync($"/api/forms/filled/{filledId}"));
        Assert.Equal("Test Completed FAI", rec.GetProperty("savedTo").GetProperty("folderName").GetString());

        // Needs permission to upload into Files.
        var role = await Json(await c.PostAsJsonAsync("/api/roles", new { name = "Test Filler", permissions = new[] { "forms.view", "forms.fill" } }));
        await c.PostAsJsonAsync("/api/users", new { displayName = "Test Filler", email = "filler@example.test", isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" });
        var u = app.Client();
        await u.PostAsJsonAsync("/api/auth/login", new { email = "filler@example.test", password = "test-password-2" });
        Assert.Equal(HttpStatusCode.Forbidden, (await u.PostAsJsonAsync($"/api/forms/filled/{filledId}/save-to-files", new { folderId = folder })).StatusCode);
    }
}
