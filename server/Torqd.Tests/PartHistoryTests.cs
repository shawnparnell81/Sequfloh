using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Torqd.Tests;

[Collection("db")]
public class PartHistoryTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task Part_history_lists_ncrs_inspections_and_fai_results_by_permission()
    {
        var admin = await app.SetupAdminAsync();
        var line = (await Json(await admin.PostAsJsonAsync("/api/eng/lines", new { name = "Test Hist Line", isHidden = false }))).GetProperty("id").GetGuid();
        Guid Part(JsonElement e) => e.GetProperty("id").GetGuid();
        var part = Part(await Json(await admin.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = "TEST-HIST", description = "Test part", drawingNumber = (string?)null, customer = (string?)null, notes = (string?)null })));
        var other = Part(await Json(await admin.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = "TEST-OTHER", description = "Test part", drawingNumber = (string?)null, customer = (string?)null, notes = (string?)null })));

        var empty = await Json(await admin.GetAsync($"/api/parts/{part}/history"));
        Assert.Equal(0, empty.GetProperty("ncrTotal").GetInt32() + empty.GetProperty("inspectionTotal").GetInt32() + empty.GetProperty("faiTotal").GetInt32());

        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/ncr", new { partId = part, found = "Test crack" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/ncr", new { partId = other, found = "Test other" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/inspections", new { partId = part, quantity = 5, reason = "Test incoming", priority = "Normal", include8D = false })).StatusCode);
        var type = (await Json(await admin.PostAsJsonAsync("/api/wo-types", new { name = "Test FAI", prefix = "TF", kind = "fai", color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();
        var made = await admin.PostAsJsonAsync("/api/wo", new { typeId = type, title = "Test FAI hist", partId = part, signOffRequired = false });
        Assert.Equal(HttpStatusCode.Created, made.StatusCode);
        var wo = (await Json(made)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/wo/{wo}/close", new { reason = "Test out of tolerance", faiResult = "Fail" })).StatusCode);

        var h = await Json(await admin.GetAsync($"/api/parts/{part}/history"));
        Assert.Equal(1, h.GetProperty("ncrTotal").GetInt32());
        Assert.Equal("Test crack", h.GetProperty("ncrs")[0].GetProperty("found").GetString());
        Assert.Equal(1, h.GetProperty("inspectionTotal").GetInt32());
        Assert.Equal(1, h.GetProperty("faiTotal").GetInt32());
        Assert.Equal("Fail", h.GetProperty("fai")[0].GetProperty("faiResult").GetString());

        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test eng only", permissions = new[] { "engineering.view" } }));
        await admin.PostAsJsonAsync("/api/users", new { displayName = "Test Eng", email = "hist-eng@example.test", isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" });
        var eng = app.Client();
        await eng.PostAsJsonAsync("/api/auth/login", new { email = "hist-eng@example.test", password = "test-password-2" });
        var limited = await Json(await eng.GetAsync($"/api/parts/{part}/history"));
        Assert.Equal(JsonValueKind.Null, limited.GetProperty("ncrs").ValueKind);
        Assert.Equal(JsonValueKind.Null, limited.GetProperty("inspections").ValueKind);
        Assert.Equal(JsonValueKind.Null, limited.GetProperty("fai").ValueKind);
        Assert.Equal(0, limited.GetProperty("ncrTotal").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/parts/{Guid.NewGuid()}/history")).StatusCode);
    }
}
