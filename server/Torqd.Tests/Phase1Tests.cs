using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Torqd.Tests;

[Collection("db")]
public class Phase1Tests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task<JsonElement> Json(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>());

    private async Task<HttpClient> SignIn(string email, string password)
    {
        var c = app.Client();
        var r = await c.PostAsJsonAsync("/api/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return c;
    }

    private static async Task<Guid> CreateRole(HttpClient admin, string name, params string[] perms)
    {
        var r = await admin.PostAsJsonAsync("/api/roles", new { name, description = "test role", permissions = perms });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> CreateUser(HttpClient admin, string email, params Guid[] roleIds)
    {
        var r = await admin.PostAsJsonAsync("/api/users", new { displayName = "Test " + email, email, isActive = true, roleIds, mustChangePassword = false, password = "test-password-2" });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Setup_runs_once_and_gives_the_first_account_every_permission_through_a_named_role()
    {
        var anon = app.Client();
        Assert.True((await Json(await anon.GetAsync("/api/setup"))).GetProperty("needed").GetBoolean());

        var admin = await app.SetupAdminAsync();
        var me = await Json(await admin.GetAsync("/api/me"));
        Assert.Equal(Torqd.Api.Domain.Permissions.Catalog.Count, me.GetProperty("permissions").GetArrayLength());

        var roles = await Json(await admin.GetAsync("/api/roles"));
        Assert.Equal("Test Admin Role", roles[0].GetProperty("name").GetString());

        var again = await anon.PostAsJsonAsync("/api/setup", new { displayName = "X", email = "x@example.test", password = "test-password-9", roleName = "R" });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task Sign_in_rejects_wrong_password_and_signed_out_requests()
    {
        await app.SetupAdminAsync();
        var c = app.Client();
        var bad = await c.PostAsJsonAsync("/api/auth/login", new { email = "test.admin@example.test", password = "wrong-password" });
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/me")).StatusCode);
    }

    [Fact]
    public async Task Every_reply_carries_the_browser_security_headers()
    {
        var r = await app.Client().GetAsync("/api/setup");
        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("SAMEORIGIN", r.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("strict-origin-when-cross-origin", r.Headers.GetValues("Referrer-Policy").Single());
    }

    [Fact]
    public async Task Writes_without_the_request_header_are_refused()
    {
        var c = app.CreateClient();
        var r = await c.PostAsJsonAsync("/api/auth/login", new { email = "a@example.test", password = "x" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Permissions_come_only_from_roles_the_admin_assigns()
    {
        var admin = await app.SetupAdminAsync();
        var viewer = await CreateRole(admin, "Test Viewer", "users.view");
        await CreateUser(admin, "test.viewer@example.test", viewer);
        await CreateUser(admin, "test.norole@example.test");

        var v = await SignIn("test.viewer@example.test", "test-password-2");
        Assert.Equal(HttpStatusCode.OK, (await v.GetAsync("/api/users")).StatusCode);
        var post = await v.PostAsJsonAsync("/api/users", new { displayName = "T", email = "t@example.test", isActive = true, mustChangePassword = false, password = "test-password-3" });
        Assert.Equal(HttpStatusCode.Forbidden, post.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.GetAsync("/api/admin/audit")).StatusCode);

        var n = await SignIn("test.norole@example.test", "test-password-2");
        var none = (await Json(await n.GetAsync("/api/me"))).GetProperty("permissions").EnumerateArray().Select(p => p.GetString()).ToHashSet();
        Assert.Equal(Torqd.Api.Domain.Permissions.Standard.Count, none.Count);
        Assert.Contains("ncr.view", none);
        Assert.DoesNotContain("ncr.delete", none);
        Assert.DoesNotContain("users.view", none);
        Assert.Equal(HttpStatusCode.Forbidden, (await n.GetAsync("/api/users")).StatusCode);

        // Granting the permission to the role takes effect without any code change.
        var put = await admin.PutAsJsonAsync($"/api/roles/{viewer}", new { name = "Test Viewer", permissions = new[] { "users.view", "users.manage" } });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var post2 = await v.PostAsJsonAsync("/api/users", new { displayName = "T", email = "t@example.test", isActive = true, mustChangePassword = false, password = "test-password-3" });
        Assert.Equal(HttpStatusCode.Created, post2.StatusCode);
    }

    [Fact]
    public async Task Records_can_be_edited_and_deleted_with_validation()
    {
        var admin = await app.SetupAdminAsync();
        var id = await CreateUser(admin, "test.edit@example.test");
        var dup = await admin.PostAsJsonAsync("/api/users", new { displayName = "D", email = "TEST.EDIT@example.test", isActive = true, mustChangePassword = false, password = "test-password-4" });
        Assert.Equal(HttpStatusCode.Conflict, dup.StatusCode);

        var edit = await admin.PutAsJsonAsync($"/api/users/{id}", new { displayName = "Test Edited", email = "test.edit@example.test", isActive = false });
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        var u = await Json(await admin.GetAsync($"/api/users/{id}"));
        Assert.Equal("Test Edited", u.GetProperty("displayName").GetString());
        Assert.False(u.GetProperty("isActive").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/users/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/users/{id}")).StatusCode);

        var badPerm = await admin.PostAsJsonAsync("/api/roles", new { name = "Bad", permissions = new[] { "made.up" } });
        Assert.Equal(HttpStatusCode.BadRequest, badPerm.StatusCode);
    }

    [Fact]
    public async Task Changes_that_would_lock_everyone_out_of_role_management_are_refused()
    {
        var admin = await app.SetupAdminAsync();
        var roles = await Json(await admin.GetAsync("/api/roles"));
        var adminRole = roles[0].GetProperty("id").GetGuid();
        var me = (await Json(await admin.GetAsync("/api/me"))).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/roles/{adminRole}")).StatusCode);
        var strip = await admin.PutAsJsonAsync($"/api/roles/{adminRole}", new { name = "Test Admin Role", permissions = new[] { "users.view" } });
        Assert.Equal(HttpStatusCode.Conflict, strip.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/users/{me}")).StatusCode);
        Assert.Equal(Torqd.Api.Domain.Permissions.Catalog.Count, (await Json(await admin.GetAsync("/api/me"))).GetProperty("permissions").GetArrayLength());
    }

    [Fact]
    public async Task Change_history_is_always_on_and_cannot_be_switched_off()
    {
        var admin = await app.SetupAdminAsync();
        Assert.True((await Json(await admin.GetAsync("/api/admin/audit/settings"))).GetProperty("enabled").GetBoolean());
        // The old switch is gone.
        Assert.False((await admin.PutAsJsonAsync("/api/admin/audit/settings", new { enabled = false })).IsSuccessStatusCode);
        Assert.True((await Json(await admin.GetAsync("/api/admin/audit/settings"))).GetProperty("enabled").GetBoolean());

        await CreateRole(admin, "Test Recorded Role");
        await admin.GetAsync("/api/roles"); // reads are never recorded
        var entries = await Json(await admin.GetAsync("/api/admin/audit"));
        var mine = entries.EnumerateArray().Where(e => e.GetProperty("summary").GetString()!.Contains("Test Recorded Role")).ToList();
        Assert.Single(mine);
        Assert.Equal("create", mine[0].GetProperty("action").GetString());
        Assert.Equal("Test Admin", mine[0].GetProperty("userName").GetString());
    }

    [Fact]
    public async Task Search_finds_records_the_user_may_see_and_flags_exact_scans()
    {
        var admin = await app.SetupAdminAsync();
        await CreateUser(admin, "test.scan@example.test");
        var hits = await Json(await admin.GetAsync("/api/search?q=test.scan@example.test"));
        Assert.Equal(1, hits.GetArrayLength());
        Assert.True(hits[0].GetProperty("exact").GetBoolean());
        Assert.StartsWith("/admin/users/", hits[0].GetProperty("path").GetString());

        Assert.Equal(0, (await Json(await admin.GetAsync("/api/search?q=%25"))).EnumerateArray().Count(h => h.GetProperty("title").GetString() == "%"));

        await CreateUser(admin, "test.blind@example.test");
        var blind = await SignIn("test.blind@example.test", "test-password-2");
        Assert.Equal(0, (await Json(await blind.GetAsync("/api/search?q=test"))).GetArrayLength());
    }

    [Fact]
    public async Task Document_server_and_assistant_stay_off_until_configured()
    {
        var admin = await app.SetupAdminAsync();
        var cfg = await Json(await admin.GetAsync("/api/config"));
        Assert.False(cfg.GetProperty("documentServer").GetProperty("configured").GetBoolean());
        Assert.False(cfg.GetProperty("assistant").GetProperty("enabled").GetBoolean());
        var ask = await admin.PostAsJsonAsync("/api/assistant/ask", new { question = "test" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ask.StatusCode);
    }
}
