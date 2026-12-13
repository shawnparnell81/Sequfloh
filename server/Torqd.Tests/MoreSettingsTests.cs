using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Torqd.Tests;

/// <summary>More settings and personal choices. Defaults match the way the app already works.</summary>
[Collection("db")]
public class MoreSettingsTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;
    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task More_settings_start_as_the_app_works_today_and_a_bad_time_zone_is_refused()
    {
        var c = await app.SetupAdminAsync();
        var more = (await Json(await c.GetAsync("/api/admin/settings"))).GetProperty("values").GetProperty("more");
        Assert.Equal("", more.GetProperty("applicationName").GetString());
        Assert.Equal("MM/DD/YYYY", more.GetProperty("dateFormat").GetString());
        Assert.Equal("America/New_York", more.GetProperty("timeZone").GetString());
        Assert.Equal("", more.GetProperty("allowedDomains").GetString());
        Assert.Equal("/", more.GetProperty("landingPage").GetString());
        Assert.Equal("Approved for release", more.GetProperty("approvalStatement").GetString());
        Assert.False(more.GetProperty("preventSelfApproval").GetBoolean());
        Assert.False(more.GetProperty("releasedInstructionsOnly").GetBoolean());
        Assert.False(more.GetProperty("technicianSignoffRequired").GetBoolean());
        Assert.False(more.GetProperty("pendingReview").GetBoolean());

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/admin/settings/more", new { timeZone = "Not/AZone" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync("/api/admin/settings/more", new { timeZone = "UTC", applicationName = "Shop" })).StatusCode);
        var saved = (await Json(await c.GetAsync("/api/settings"))).GetProperty("more");
        Assert.Equal("UTC", saved.GetProperty("timeZone").GetString());
        Assert.Equal("Shop", saved.GetProperty("applicationName").GetString());
        Assert.Equal("MM/DD/YYYY", saved.GetProperty("dateFormat").GetString());
    }

    [Fact]
    public async Task Personal_choices_save_for_the_signed_in_person_only()
    {
        var c = await app.SetupAdminAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Client().GetAsync("/api/me/preferences")).StatusCode);
        var empty = await Json(await c.GetAsync("/api/me/preferences"));
        Assert.Equal(JsonValueKind.Object, empty.ValueKind);
        Assert.Empty(empty.EnumerateObject());

        var saved = await Json(await c.PutAsJsonAsync("/api/me/preferences", new { theme = "dark", dateFormat = "DD/MM/YYYY", landing = "/my-day", look = new { accent = "#2563eb", contrast = true, soft = false } }));
        Assert.Equal("dark", saved.GetProperty("theme").GetString());
        Assert.Equal("DD/MM/YYYY", saved.GetProperty("dateFormat").GetString());
        Assert.Equal("#2563eb", saved.GetProperty("look").GetProperty("accent").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/me/preferences", new { look = new { accent = "blue", contrast = false, soft = false } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/me/preferences", new { theme = "purple" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/me/preferences", new { landing = "/nope" })).StatusCode);

        var cleared = await Json(await c.PutAsJsonAsync("/api/me/preferences", new { theme = (string?)null, dateFormat = (string?)null, landing = (string?)null }));
        Assert.False(cleared.TryGetProperty("theme", out _));
    }

    [Fact]
    public async Task Allowed_domains_block_a_new_account_and_blank_does_not()
    {
        var c = await app.SetupAdminAsync();
        var role = (await Json(await c.GetAsync("/api/roles"))).EnumerateArray().First().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await c.PostAsJsonAsync("/api/users", new { displayName = "Test Any", email = "any@example.test", password = "test-password-2", roleIds = new[] { role }, mustChangePassword = false })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync("/api/admin/settings/more", new { allowedDomains = "example.test" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/users", new { displayName = "Test Other", email = "other@gmail.com", password = "test-password-2", roleIds = new[] { role }, mustChangePassword = false })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await c.PostAsJsonAsync("/api/users", new { displayName = "Test Work", email = "work@example.test", password = "test-password-2", roleIds = new[] { role }, mustChangePassword = false })).StatusCode);
    }

    static MultipartFormDataContent Wi(string number) => new()
    {
        { new StringContent(number), "number" }, { new StringContent("T"), "title" }, { new StringContent("A"), "revision" },
        { new ByteArrayContent("wi"u8.ToArray()), "file", number + ".docx" },
    };

    [Fact]
    public async Task Author_can_approve_until_the_setting_is_on_and_only_released_instructions_are_offered_when_that_is_on()
    {
        var admin = await app.SetupAdminAsync();
        var id = (await Json(await admin.PostAsync("/api/eng/wi", Wi("WI-MORE")))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/eng/wi/{id}/submit", null)).StatusCode);
        var signed = await admin.PostAsJsonAsync($"/api/eng/wi/{id}/approve", new { password = "test-password-1", signature = "Test Admin", meaning = "" });
        Assert.Equal(HttpStatusCode.OK, signed.StatusCode);

        var second = (await Json(await admin.PostAsync("/api/eng/wi", Wi("WI-SELF")))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/eng/wi/{second}/submit", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/api/admin/settings/more", new { preventSelfApproval = true })).StatusCode);
        var blocked = await admin.PostAsJsonAsync($"/api/eng/wi/{second}/approve", new { password = "test-password-1", signature = "Test Admin", meaning = "" });
        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);

        var roleRes = await admin.PostAsJsonAsync("/api/roles", new { name = "Test Approver", permissions = new[] { "wi.approve", "engineering.view" } });
        Assert.True(roleRes.IsSuccessStatusCode, await roleRes.Content.ReadAsStringAsync());
        var role = await Json(roleRes);
        var made = await admin.PostAsJsonAsync("/api/users", new { displayName = "Test Other", email = "other.approver@example.test", password = "test-password-2", isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false });
        Assert.True(made.IsSuccessStatusCode, await made.Content.ReadAsStringAsync());
        var other = app.Client();
        var login = await other.PostAsJsonAsync("/api/auth/login", new { email = "other.approver@example.test", password = "test-password-2" });
        Assert.True(login.IsSuccessStatusCode, await login.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await other.PostAsJsonAsync($"/api/eng/wi/{second}/approve", new { password = "test-password-2", signature = "Test Other", meaning = "" })).StatusCode);

        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsync("/api/eng/wi", Wi("WI-DRAFT"))).StatusCode);
        var listed = (await Json(await admin.GetAsync("/api/wo/work-instructions"))).EnumerateArray().Select(w => w.GetProperty("status").GetString()).ToList();
        Assert.Contains("Draft", listed);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/api/admin/settings/more", new { releasedInstructionsOnly = true })).StatusCode);
        var released = (await Json(await admin.GetAsync("/api/wo/work-instructions"))).EnumerateArray().Select(w => w.GetProperty("status").GetString()).ToList();
        Assert.DoesNotContain("Draft", released);
        Assert.Contains("Released", released);
    }

    [Fact]
    public async Task Sign_off_stays_optional_until_the_setting_is_on_and_pending_review_is_quiet_until_then()
    {
        var admin = await app.SetupAdminAsync();
        var type = (await Json(await admin.PostAsJsonAsync("/api/wo-types", new { name = "Test More", prefix = "TM", kind = "standard", color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();
        var open = (await Json(await admin.PostAsJsonAsync("/api/wo", new { typeId = type, title = "Test optional sign-off", signOffRequired = false }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/wo/{open}/close", new { reason = (string?)null })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/api/admin/settings/more", new { technicianSignoffRequired = true, pendingReview = true })).StatusCode);
        var held = (await Json(await admin.PostAsJsonAsync("/api/wo", new { typeId = type, title = "Test required sign-off", signOffRequired = false }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/wo/{held}/close", new { reason = (string?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/wo/{held}/signoff", new { reason = "Test signed" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/wo/{held}/close", new { reason = (string?)null })).StatusCode);

        var id = (await Json(await admin.PostAsync("/api/eng/wi", Wi("WI-BELL")))).GetProperty("id").GetGuid();
        var before = (await Json(await admin.GetAsync("/api/notifications"))).GetProperty("items").EnumerateArray().Select(n => n.GetProperty("kind").GetString()).ToList();
        Assert.DoesNotContain("review", before);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/eng/wi/{id}/submit", null)).StatusCode);
        var after = (await Json(await admin.GetAsync("/api/notifications"))).GetProperty("items").EnumerateArray().ToList();
        Assert.Contains(after, n => n.GetProperty("kind").GetString() == "review" && n.GetProperty("title").GetString()!.Contains("WI-BELL"));
    }
}
