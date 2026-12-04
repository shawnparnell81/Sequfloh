using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Torqd.Tests;

[Collection("db")]
public class PasswordChangeTests(TestApp app) : IAsyncLifetime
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

    private static async Task<Guid> ViewerRole(HttpClient admin)
    {
        var r = await admin.PostAsJsonAsync("/api/roles", new { name = "Test Viewer", permissions = new[] { "users.view" } });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task First_run_account_is_not_asked_to_change_its_password()
    {
        var admin = await app.SetupAdminAsync();
        var me = await Json(await admin.GetAsync("/api/me"));
        Assert.False(me.GetProperty("mustChangePassword").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/users")).StatusCode);
    }

    [Fact]
    public async Task New_user_must_change_password_before_using_the_app()
    {
        var admin = await app.SetupAdminAsync();
        var roleId = await ViewerRole(admin);
        var created = await admin.PostAsJsonAsync("/api/users", new { displayName = "Test New", email = "test.new@example.test", isActive = true, roleIds = new[] { roleId }, password = "test-password-2" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await Json(created)).GetProperty("id").GetGuid();
        var rec = await Json(await admin.GetAsync($"/api/users/{id}"));
        Assert.True(rec.GetProperty("mustChangePassword").GetBoolean());
        Assert.False(rec.GetProperty("passwordChangeExempt").GetBoolean());

        var user = await SignIn("test.new@example.test", "test-password-2");
        var me = await Json(await user.GetAsync("/api/me"));
        Assert.True(me.GetProperty("mustChangePassword").GetBoolean());

        var blocked = await user.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Contains("change your password", (await Json(blocked)).GetProperty("error").GetString());

        Assert.Equal(HttpStatusCode.BadRequest, (await user.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = "wrong-password-x", newPassword = "test-password-9" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await user.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = "test-password-2", newPassword = "test-password-2" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await user.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = "test-password-2", newPassword = "short" })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await user.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = "test-password-2", newPassword = "test-password-9" })).StatusCode);
        var after = await Json(await user.GetAsync("/api/me"));
        Assert.False(after.GetProperty("mustChangePassword").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await user.GetAsync("/api/users")).StatusCode);

        // The old password no longer works; the new one does.
        var stale = app.Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await stale.PostAsJsonAsync("/api/auth/login", new { email = "test.new@example.test", password = "test-password-2" })).StatusCode);
        var again = await SignIn("test.new@example.test", "test-password-9");
        Assert.False((await Json(await again.GetAsync("/api/me"))).GetProperty("mustChangePassword").GetBoolean());
    }

    [Fact]
    public async Task Admin_password_reset_requires_a_change_at_next_sign_in()
    {
        var admin = await app.SetupAdminAsync();
        var roleId = await ViewerRole(admin);
        var created = await admin.PostAsJsonAsync("/api/users", new { displayName = "Test Reset", email = "test.reset@example.test", isActive = true, roleIds = new[] { roleId }, mustChangePassword = false, password = "test-password-2" });
        var id = (await Json(created)).GetProperty("id").GetGuid();
        var user = await SignIn("test.reset@example.test", "test-password-2");
        Assert.Equal(HttpStatusCode.OK, (await user.GetAsync("/api/users")).StatusCode);

        var reset = await admin.PutAsJsonAsync($"/api/users/{id}", new { displayName = "Test Reset", email = "test.reset@example.test", isActive = true, roleIds = new[] { roleId }, password = "test-password-8" });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.True((await Json(await admin.GetAsync($"/api/users/{id}"))).GetProperty("mustChangePassword").GetBoolean());

        var afterReset = await SignIn("test.reset@example.test", "test-password-8");
        Assert.True((await Json(await afterReset.GetAsync("/api/me"))).GetProperty("mustChangePassword").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await afterReset.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await afterReset.PostAsJsonAsync("/api/auth/logout", new { })).StatusCode);
    }

    [Fact]
    public async Task Invite_joiners_are_not_asked_to_change_the_password_they_chose()
    {
        var admin = await app.SetupAdminAsync();
        var made = await Json(await admin.PostAsJsonAsync("/api/users/invites", new { displayName = "Test Invitee", email = "test.invitee@example.test" }));
        var token = made.GetProperty("link").GetString()!.Split("/invite/")[1];
        var guest = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await guest.PostAsJsonAsync($"/api/invites/{token}/accept", new { password = "test-password-3" })).StatusCode);
        Assert.False((await Json(await guest.GetAsync("/api/me"))).GetProperty("mustChangePassword").GetBoolean());
        var blocked = await guest.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.DoesNotContain("change your password", (await Json(blocked)).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Admin_and_Shawn_accounts_are_never_forced_to_change_password()
    {
        var admin = await app.SetupAdminAsync();
        var role = await admin.PostAsJsonAsync("/api/roles", new { name = "Test Viewer", permissions = new[] { "users.view" } });
        var roleId = (await Json(role)).GetProperty("id").GetGuid();
        foreach (var email in new[] { "admin@torqd.com", "sparnell@dm-access.com" })
        {
            var created = await admin.PostAsJsonAsync("/api/users", new { displayName = "Test " + email, email, isActive = true, roleIds = new[] { roleId }, mustChangePassword = true, password = "test-password-2" });
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var id = (await Json(created)).GetProperty("id").GetGuid();
            var rec = await Json(await admin.GetAsync($"/api/users/{id}"));
            Assert.False(rec.GetProperty("mustChangePassword").GetBoolean());
            Assert.True(rec.GetProperty("passwordChangeExempt").GetBoolean());

            var user = await SignIn(email, "test-password-2");
            Assert.False((await Json(await user.GetAsync("/api/me"))).GetProperty("mustChangePassword").GetBoolean());
            Assert.Equal(HttpStatusCode.OK, (await user.GetAsync("/api/users")).StatusCode);

            var reset = await admin.PutAsJsonAsync($"/api/users/{id}", new { displayName = "Test " + email, email, isActive = true, roleIds = new[] { roleId }, mustChangePassword = true, password = "test-password-8" });
            Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
            Assert.False((await Json(await admin.GetAsync($"/api/users/{id}"))).GetProperty("mustChangePassword").GetBoolean());

            var after = await SignIn(email, "test-password-8");
            Assert.False((await Json(await after.GetAsync("/api/me"))).GetProperty("mustChangePassword").GetBoolean());
            Assert.Equal(HttpStatusCode.OK, (await after.GetAsync("/api/users")).StatusCode);
        }
    }

    [Fact]
    public async Task Admin_can_clear_the_flag_without_changing_the_password()
    {
        var admin = await app.SetupAdminAsync();
        var roleId = await ViewerRole(admin);
        var created = await admin.PostAsJsonAsync("/api/users", new { displayName = "Test Flag", email = "test.flag@example.test", isActive = true, roleIds = new[] { roleId }, password = "test-password-2" });
        var id = (await Json(created)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/users/{id}", new { displayName = "Test Flag", email = "test.flag@example.test", isActive = true, roleIds = new[] { roleId }, mustChangePassword = false })).StatusCode);
        var user = await SignIn("test.flag@example.test", "test-password-2");
        Assert.False((await Json(await user.GetAsync("/api/me"))).GetProperty("mustChangePassword").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await user.GetAsync("/api/users")).StatusCode);
    }
}
