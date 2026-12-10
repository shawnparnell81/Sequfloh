using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Torqd.Tests;

[Collection("db")]
public class QualityDashboardTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    async Task<HttpClient> UserWith(HttpClient admin, string email, params string[] perms)
    {
        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test " + email, permissions = perms }));
        await admin.PostAsJsonAsync("/api/users", new { displayName = "Test " + email, email, isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" });
        var c = app.Client();
        await c.PostAsJsonAsync("/api/auth/login", new { email, password = "test-password-2" });
        return c;
    }

    [Fact]
    public async Task Dashboard_counts_open_late_and_ranks_ncr_parts()
    {
        var admin = await app.SetupAdminAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Client().GetAsync("/api/quality/dashboard")).StatusCode);

        var type = (await Json(await admin.PostAsJsonAsync("/api/wo-types", new { name = "Test Dash", prefix = "TD", kind = "standard", color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();
        await admin.PostAsJsonAsync("/api/wo", new { typeId = type, title = "Test late", signOffRequired = false, dueDate = "2026-05-01" });
        await admin.PostAsJsonAsync("/api/wo", new { typeId = type, title = "Test on time", signOffRequired = false, dueDate = "2099-07-01" });
        var lineId = (await Json(await admin.PostAsJsonAsync("/api/eng/lines", new { name = "Test Dash Line", isHidden = false }))).GetProperty("id").GetGuid();
        var partId = (await Json(await admin.PostAsJsonAsync("/api/eng/parts", new { productLineId = lineId, partNumber = "TEST-DASH-A", description = "Test part", drawingNumber = (string?)null, customer = (string?)null, notes = (string?)null }))).GetProperty("id").GetGuid();
        var partB = (await Json(await admin.PostAsJsonAsync("/api/eng/parts", new { productLineId = lineId, partNumber = "TEST-DASH-B", description = "Test part", drawingNumber = (string?)null, customer = (string?)null, notes = (string?)null }))).GetProperty("id").GetGuid();
        await admin.PostAsJsonAsync("/api/inspections", new { partId, quantity = 1, reason = "Test", requestedDate = "2026-05-15", priority = "Normal", include8D = false });

        var first = await Json(await admin.PostAsJsonAsync("/api/ncr", new { partId, quantityAffected = 3, found = "Test burr" }));
        await admin.PostAsJsonAsync("/api/ncr", new { partId, quantityAffected = 2, found = "Test scratch" });
        await admin.PostAsJsonAsync("/api/ncr", new { partId = partB, found = "Test dent" });
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/ncr/{first.GetProperty("id").GetGuid()}/decision", new { repairable = "Yes" })).StatusCode);

        var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
        var r = await admin.GetAsync($"/api/quality/dashboard?days=7&today={today}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var dash = await Json(r);
        Assert.Equal(30, dash.GetProperty("days").GetInt32());

        var ncr = dash.GetProperty("ncr");
        Assert.Equal(2, ncr.GetProperty("open").GetInt32());
        Assert.Equal(2, ncr.GetProperty("needsDecision").GetInt32());
        Assert.Equal(3, ncr.GetProperty("opened").GetInt32());
        Assert.Equal(5, ncr.GetProperty("quantity").GetInt32());
        var parts = ncr.GetProperty("byPart").EnumerateArray().Select(p => (p.GetProperty("partNumber").GetString(), p.GetProperty("count").GetInt32())).ToList();
        Assert.Equal([("TEST-DASH-A", 2), ("TEST-DASH-B", 1)], parts);
        Assert.Equal(0, ncr.GetProperty("otherCount").GetInt32());
        Assert.Equal("Repair", ncr.GetProperty("dispositions").EnumerateArray().Single().GetProperty("name").GetString());

        var insp = dash.GetProperty("inspections");
        Assert.Equal(1, insp.GetProperty("open").GetInt32());
        Assert.Equal(1, insp.GetProperty("overdue").GetInt32());
        Assert.Equal(1, insp.GetProperty("requested").GetInt32());

        var wo = dash.GetProperty("workOrders");
        Assert.Equal(2, wo.GetProperty("open").GetInt32());
        Assert.Equal(1, wo.GetProperty("overdue").GetInt32());

        var oldDay = await Json(await admin.GetAsync("/api/quality/dashboard?days=90&today=2026-06-01"));
        Assert.Equal(1, oldDay.GetProperty("workOrders").GetProperty("overdue").GetInt32());
        Assert.Equal(90, oldDay.GetProperty("days").GetInt32());

        var later = Uri.EscapeDataString(DateTime.UtcNow.AddHours(1).ToString("o"));
        Assert.Equal(0, (await Json(await admin.GetAsync($"/api/quality/dashboard?today={today}&from={later}"))).GetProperty("ncr").GetProperty("opened").GetInt32());

        var floor = await UserWith(admin, "dash-floor@example.test", "wo.view");
        var limited = await Json(await floor.GetAsync($"/api/quality/dashboard?today={today}"));
        Assert.Equal(JsonValueKind.Null, limited.GetProperty("ncr").ValueKind);
        Assert.Equal(JsonValueKind.Null, limited.GetProperty("inspections").ValueKind);
        Assert.Equal(2, limited.GetProperty("workOrders").GetProperty("open").GetInt32());

        var files = await UserWith(admin, "dash-files@example.test", "files.view");
        Assert.Equal(HttpStatusCode.Forbidden, (await files.GetAsync("/api/quality/dashboard")).StatusCode);
    }
}
