using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Torqd.Tests;

[Collection("db")]
public class WorkOrderTemplateTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task Templates_save_load_and_delete_without_making_orders()
    {
        var admin = await app.SetupAdminAsync();
        var line = (await Json(await admin.PostAsJsonAsync("/api/eng/lines", new { name = "Test Tpl Line", isHidden = false }))).GetProperty("id").GetGuid();
        var part = (await Json(await admin.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = "TEST-TPL", description = "Test part", drawingNumber = (string?)null, customer = (string?)null, notes = (string?)null }))).GetProperty("id").GetGuid();
        var repair = (await Json(await admin.PostAsJsonAsync("/api/wo-types", new { name = "Test Repair", prefix = "TR", kind = "repair", color = "blue", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();
        var before = (await Json(await admin.GetAsync("/api/wo"))).GetArrayLength();

        var save = await admin.PostAsJsonAsync("/api/wo-templates", new
        {
            name = "Test weekly repair", typeId = repair, title = "Test rebuild", partId = part, partNumber = "TEST-TPL", customer = "Test Co", quantity = 4,
            notes = "Test notes", priority = "Normal", signOffRequired = true, include8D = true, workInstructionId = (Guid?)null, validationFormId = (Guid?)null,
            parts = new[] { new { partNumber = "TEST-SEAL", description = "Test seal", quantity = 2m, notes = (string?)null } },
        });
        Assert.Equal(HttpStatusCode.Created, save.StatusCode);
        var id = (await Json(save)).GetProperty("id").GetGuid();
        Assert.Equal(before, (await Json(await admin.GetAsync("/api/wo"))).GetArrayLength());

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/wo-templates", new { name = "test WEEKLY repair", typeId = repair, signOffRequired = false, include8D = false })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/wo-templates", new { name = " ", typeId = repair, signOffRequired = false, include8D = false })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/wo-templates", new { name = "Test bad type", typeId = Guid.NewGuid(), signOffRequired = false, include8D = false })).StatusCode);

        var list = await Json(await admin.GetAsync("/api/wo-templates"));
        Assert.Equal("Test weekly repair", Assert.Single(list.EnumerateArray()).GetProperty("name").GetString());
        var t = await Json(await admin.GetAsync($"/api/wo-templates/{id}"));
        Assert.Equal("Test rebuild", t.GetProperty("title").GetString());
        Assert.Equal("TEST-TPL", t.GetProperty("part").GetProperty("partNumber").GetString());
        Assert.Equal(4, t.GetProperty("quantity").GetInt32());
        Assert.True(t.GetProperty("signOffRequired").GetBoolean());
        Assert.Equal("TEST-SEAL", Assert.Single(t.GetProperty("parts").EnumerateArray()).GetProperty("partNumber").GetString());

        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test creator", permissions = new[] { "wo.view", "wo.create" } }));
        await admin.PostAsJsonAsync("/api/users", new { displayName = "Test Creator", email = "tpl-creator@example.test", isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" });
        var creator = app.Client();
        await creator.PostAsJsonAsync("/api/auth/login", new { email = "tpl-creator@example.test", password = "test-password-2" });
        Assert.Equal(HttpStatusCode.OK, (await creator.GetAsync($"/api/wo-templates/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await creator.DeleteAsync($"/api/wo-templates/{id}")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/wo-templates/{id}")).StatusCode);
        Assert.Equal(0, (await Json(await admin.GetAsync("/api/wo-templates"))).GetArrayLength());
    }
}
