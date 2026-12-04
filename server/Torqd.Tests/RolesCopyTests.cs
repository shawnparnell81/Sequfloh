using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Torqd.Tests;

[Collection("db")]
public class RolesCopyTests(TestApp app) : IAsyncLifetime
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

    private static async Task CreateUser(HttpClient admin, string email, params Guid[] roleIds)
    {
        var r = await admin.PostAsJsonAsync("/api/users", new { displayName = "Test " + email, email, isActive = true, roleIds, mustChangePassword = false, password = "test-password-2" });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
    }

    [Fact]
    public async Task Copy_creates_a_role_with_the_same_permissions_under_a_new_name()
    {
        var admin = await app.SetupAdminAsync();
        var techId = await CreateRole(admin, "Quality Lab Tech", "time.log");
        var made = await admin.PostAsJsonAsync("/api/roles", new { name = "Quality Manager", description = "test role", permissions = new[] { "users.view", "wo.view" }, timeManagedRoleIds = new[] { techId } });
        Assert.Equal(HttpStatusCode.Created, made.StatusCode);
        var sourceId = (await Json(made)).GetProperty("id").GetGuid();
        await CreateUser(admin, "test.qm@example.test", sourceId);

        var copy = await admin.PostAsJsonAsync($"/api/roles/{sourceId}/copy", new { name = "Engineering Manager", description = "Same permissions" });
        Assert.Equal(HttpStatusCode.Created, copy.StatusCode);
        var id = (await Json(copy)).GetProperty("id").GetGuid();
        Assert.NotEqual(sourceId, id);

        var created = await Json(await admin.GetAsync($"/api/roles/{id}"));
        Assert.Equal("Engineering Manager", created.GetProperty("name").GetString());
        Assert.Equal("Same permissions", created.GetProperty("description").GetString());
        Assert.Equal(0, created.GetProperty("userCount").GetInt32());
        var perms = created.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()).OrderBy(p => p).ToArray();
        Assert.Equal(new[] { "users.view", "wo.view" }, perms);
        var scopes = created.GetProperty("timeManagedRoleIds").EnumerateArray().Select(x => x.GetGuid()).ToArray();
        Assert.Equal(new[] { techId }, scopes);

        var source = await Json(await admin.GetAsync($"/api/roles/{sourceId}"));
        Assert.Equal(1, source.GetProperty("userCount").GetInt32());
        Assert.Equal("Quality Manager", source.GetProperty("name").GetString());
        Assert.Equal(new[] { techId }, source.GetProperty("timeManagedRoleIds").EnumerateArray().Select(x => x.GetGuid()).ToArray());
    }

    [Fact]
    public async Task Copy_refuses_a_duplicate_name_and_missing_source_or_permission()
    {
        var admin = await app.SetupAdminAsync();
        var sourceId = await CreateRole(admin, "Quality Manager", "users.view");

        var blank = await admin.PostAsJsonAsync($"/api/roles/{sourceId}/copy", new { name = "  ", description = "x" });
        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal("Role name is required.", (await Json(blank)).GetProperty("error").GetString());

        var taken = await admin.PostAsJsonAsync($"/api/roles/{sourceId}/copy", new { name = "Quality Manager", description = "x" });
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Equal("A role with that name already exists.", (await Json(taken)).GetProperty("error").GetString());

        var missing = await admin.PostAsJsonAsync($"/api/roles/{Guid.NewGuid()}/copy", new { name = "Engineering Manager" });
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        var viewer = await CreateRole(admin, "Test Viewer", "users.view", "users.manage");
        await CreateUser(admin, "test.viewer@example.test", viewer);
        var v = await SignIn("test.viewer@example.test", "test-password-2");
        var forbidden = await v.PostAsJsonAsync($"/api/roles/{sourceId}/copy", new { name = "Copied Viewer" });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }
}
