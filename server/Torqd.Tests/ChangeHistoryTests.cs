using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Services;

namespace Torqd.Tests;

[Collection("db")]
public class ChangeHistoryTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    static async Task<Guid> Type(HttpClient c)
    {
        var r = await c.PostAsJsonAsync("/api/wo-types", new { name = "Test Repair", prefix = "TR", kind = "repair", color = "orange", isActive = true, nextNumber = 1 });
        r.EnsureSuccessStatusCode();
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    static object Body(Guid typeId, string title, string? notes = null, object[]? parts = null) => new
    {
        typeId, title, partId = (Guid?)null, customer = (string?)null, quantity = (int?)null, notes, signOffRequired = false,
        workInstructionId = (Guid?)null, validationFormId = (Guid?)null, parts,
    };

    static async Task<JsonElement> History(HttpClient c, string type, Guid id) => await Json(await c.GetAsync($"/api/history?type={type}&id={id}"));

    [Fact]
    public async Task A_work_order_edit_records_who_when_and_each_old_and_new_value()
    {
        var c = await app.SetupAdminAsync();
        var t = await Type(c);
        var wo = await Json(await c.PostAsJsonAsync("/api/wo", Body(t, "Test original title", "first note")));
        var id = wo.GetProperty("id").GetGuid();

        var put = await c.PutAsJsonAsync($"/api/wo/{id}", Body(t, "Test changed title", "first note"));
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var h = await History(c, "work-order", id);
        Assert.Equal(2, h.GetArrayLength());
        var edit = h[0]; // newest first
        Assert.Equal("edit", edit.GetProperty("action").GetString());
        Assert.Equal("Test Admin", edit.GetProperty("userName").GetString());
        Assert.True(edit.GetProperty("at").GetDateTime() > DateTime.UtcNow.AddMinutes(-5));
        var title = edit.GetProperty("changes").EnumerateArray().Single(x => x.GetProperty("f").GetString() == "Title");
        Assert.Equal("Test original title", title.GetProperty("o").GetString());
        Assert.Equal("Test changed title", title.GetProperty("n").GetString());
        Assert.DoesNotContain(edit.GetProperty("changes").EnumerateArray(), x => x.GetProperty("f").GetString() == "Notes"); // unchanged fields aren't listed
        Assert.Equal("create", h[1].GetProperty("action").GetString());

        // The same change is listed once on the Audit trail, not twice.
        var all = await Json(await c.GetAsync("/api/admin/audit"));
        Assert.Single(all.EnumerateArray(), e => e.GetProperty("entityId").GetString() == id.ToString() && e.GetProperty("action").GetString() == "edit");
    }

    [Fact]
    public async Task Parts_that_belong_to_a_record_show_on_its_history_and_deletes_are_recorded()
    {
        var c = await app.SetupAdminAsync();
        var t = await Type(c);
        var wo = await Json(await c.PostAsJsonAsync("/api/wo", Body(t, "Test with parts", parts: [new { partNumber = "TEST-P1", description = "Test", quantity = 2, notes = (string?)null }])));
        var id = wo.GetProperty("id").GetGuid();

        var h = await History(c, "work-order", id);
        Assert.Contains(h.EnumerateArray(), e => e.GetProperty("entityType").GetString() == "work-order-part" && e.GetProperty("parentId").GetString() == id.ToString());

        var del = await c.DeleteAsync($"/api/wo/{id}");
        Assert.True(del.IsSuccessStatusCode);
        var all = await Json(await c.GetAsync("/api/admin/audit"));
        Assert.Contains(all.EnumerateArray(), e => e.GetProperty("action").GetString() == "delete" && e.GetProperty("entityId").GetString() == id.ToString());
    }

    [Fact]
    public async Task Passwords_are_never_written_into_the_history()
    {
        var admin = await app.SetupAdminAsync();
        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test Hist Role", permissions = new[] { "users.view" } }));
        var user = await Json(await admin.PostAsJsonAsync("/api/users", new { displayName = "Test Person", email = "test.person@example.test", isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" }));
        var uid = user.GetProperty("id").GetGuid();
        var r = await admin.PutAsJsonAsync($"/api/users/{uid}", new { displayName = "Test Person Renamed", email = "test.person@example.test", isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-3" });
        Assert.True(r.IsSuccessStatusCode);

        var h = await History(admin, "user", uid);
        var raw = h.GetRawText();
        Assert.Contains("Test Person Renamed", raw);
        Assert.DoesNotContain("$", raw.Replace("(hidden)", "")); // no hash text
        Assert.DoesNotContain("AQAAAA", raw);
        Assert.DoesNotContain("test-password", raw);
    }

    [Fact]
    public async Task People_without_the_audit_permission_cannot_read_user_or_setting_history_but_can_read_a_work_orders()
    {
        var admin = await app.SetupAdminAsync();
        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test Plain", permissions = new[] { "wo.view" } }));
        await admin.PostAsJsonAsync("/api/users", new { displayName = "Test Plain", email = "test.plain@example.test", isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" });
        var plain = app.Client();
        await plain.PostAsJsonAsync("/api/auth/login", new { email = "test.plain@example.test", password = "test-password-2" });
        Assert.Equal(HttpStatusCode.Forbidden, (await plain.GetAsync($"/api/history?type=user&id={Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await plain.GetAsync($"/api/history?type=work-order&id={Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await plain.GetAsync("/api/admin/audit")).StatusCode);
    }

    [Fact]
    public async Task History_lines_can_never_be_edited_or_deleted()
    {
        var admin = await app.SetupAdminAsync();
        await admin.PostAsJsonAsync("/api/roles", new { name = "Test Immutable", permissions = new[] { "users.view" } });
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TorqdDb>();
        var row = db.AuditEntries.OrderByDescending(a => a.Id).First();

        row.Summary = "tampered";
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());

        using var scope2 = app.Services.CreateScope();
        var db2 = scope2.ServiceProvider.GetRequiredService<TorqdDb>();
        db2.AuditEntries.Remove(db2.AuditEntries.OrderByDescending(a => a.Id).First());
        await Assert.ThrowsAsync<InvalidOperationException>(() => db2.SaveChangesAsync());
    }

    [Fact]
    public async Task The_admin_account_shows_as_Administrator()
    {
        var c = app.Client();
        (await c.PostAsJsonAsync("/api/setup", new { displayName = "Admin", email = "admin@torqd.com", password = "test-password-1", roleName = "Test Admin Role" })).EnsureSuccessStatusCode();
        await c.PostAsJsonAsync("/api/roles", new { name = "Test By Admin", permissions = new[] { "users.view" } });
        var all = await Json(await c.GetAsync("/api/admin/audit"));
        var line = all.EnumerateArray().First(e => e.GetProperty("summary").GetString()!.Contains("Test By Admin"));
        Assert.Equal("Administrator", line.GetProperty("userName").GetString());
        Assert.Equal("Administrator", AuditScope.NameFor("ADMIN@torqd.com", "Anything"));
        Assert.Equal("Test Person", AuditScope.NameFor("test.person@example.test", "Test Person"));
    }

    [Fact]
    public async Task A_big_import_is_listed_once_per_kind_of_record_and_linked_names_replace_ids()
    {
        var admin = await app.SetupAdminAsync();
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TorqdDb>();
            for (var i = 0; i < 160; i++) db.Brands.Add(new Brand { Name = $"Test Brand {i}", NameKey = $"test brand {i}" });
            await db.SaveChangesAsync();
        }
        var all = await Json(await admin.GetAsync("/api/admin/audit?type=brand"));
        Assert.Equal(1, all.GetArrayLength());
        Assert.Contains("160 brand records", all[0].GetProperty("summary").GetString());

        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test Linked Role", permissions = new[] { "users.view" } }));
        var user = await Json(await admin.PostAsJsonAsync("/api/users", new { displayName = "Test Linked", email = "test.linked@example.test", isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" }));
        var h = await History(admin, "user", user.GetProperty("id").GetGuid());
        var line = h.EnumerateArray().First(e => e.GetProperty("entityType").GetString() == "user-role");
        Assert.Contains(line.GetProperty("changes").EnumerateArray(), c => c.GetProperty("n").GetString() == "Test Linked Role");
        Assert.DoesNotContain(line.GetProperty("changes").EnumerateArray(), c => c.GetProperty("f").GetString() == "User");
    }
}
