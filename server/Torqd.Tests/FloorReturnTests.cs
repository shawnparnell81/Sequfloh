using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Torqd.Tests;

[Collection("db")]
public class FloorReturnTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    static async Task<Guid> Part(HttpClient c, string pn)
    {
        var line = (await Json(await c.PostAsJsonAsync("/api/eng/lines", new { name = "Test Line", isHidden = false }))).GetProperty("id").GetGuid();
        return (await Json(await c.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = pn, description = "Test", drawingNumber = (string?)null, customer = (string?)null, notes = (string?)null }))).GetProperty("id").GetGuid();
    }

    static async Task<Guid> Type(HttpClient c)
    {
        var r = await c.PostAsJsonAsync("/api/wo-types", new { name = "Test Standard", prefix = "TS", kind = "standard", color = "orange", isActive = true, nextNumber = 1 });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Inspection_requests_are_numbered_sorted_by_priority_and_become_work_orders()
    {
        var c = await app.SetupAdminAsync();
        var part = await Part(c, "TEST-1");
        var type = await Type(c);
        var a = await Json(await c.PostAsJsonAsync("/api/inspections", new { partId = part, quantity = 5, reason = "Check", priority = "Low", include8D = true }));
        var b = await Json(await c.PostAsJsonAsync("/api/inspections", new { partId = part, quantity = 2, reason = "Hot", priority = "Urgent", include8D = false }));
        var year = DateTime.UtcNow.AddHours(-5).Year;
        Assert.Equal($"IR-{year}-TEST-1", a.GetProperty("number").GetString());
        Assert.Equal($"IR-{year}-TEST-1-2", b.GetProperty("number").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/inspections", new { partId = part, priority = "Whenever", include8D = false })).StatusCode);

        var list = (await Json(await c.GetAsync("/api/inspections?status=open"))).EnumerateArray().Select(x => x.GetProperty("priority").GetString()).ToList();
        Assert.Equal(["Urgent", "Low"], list);

        var wo = await Json(await c.PostAsJsonAsync($"/api/inspections/{a.GetProperty("id").GetGuid()}/convert", new { typeId = type }));
        var d = await Json(await c.GetAsync($"/api/wo/{wo.GetProperty("id").GetGuid()}"));
        Assert.Equal("Low", d.GetProperty("priority").GetString());
        Assert.True(d.GetProperty("include8D").GetBoolean());
        Assert.Equal(5, d.GetProperty("quantity").GetInt32());
        var ir = await Json(await c.GetAsync($"/api/inspections/{a.GetProperty("id").GetGuid()}"));
        Assert.Equal("In progress", ir.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync($"/api/inspections/{a.GetProperty("id").GetGuid()}/convert", new { typeId = type })).StatusCode);
    }

    [Fact]
    public async Task Pauses_are_not_job_time_and_time_and_the_day_clock_need_no_permission()
    {
        var admin = await app.SetupAdminAsync();
        var type = await Type(admin);
        var wo = (await Json(await admin.PostAsJsonAsync("/api/wo", new { typeId = type, title = "Test order", signOffRequired = false }))).GetProperty("id").GetGuid();

        var role = (await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test Viewer", permissions = new[] { "wo.view" } }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/users", new { displayName = "Test Tech", email = "test.tech@example.test", isActive = true, roleIds = new[] { role }, mustChangePassword = false, password = "test-password-2" })).StatusCode);
        var tech = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await tech.PostAsJsonAsync("/api/auth/login", new { email = "test.tech@example.test", password = "test-password-2" })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await tech.PostAsync("/api/day/in", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await tech.PostAsync("/api/day/in", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tech.PostAsync($"/api/wo/{wo}/start", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tech.PostAsJsonAsync("/api/time/pause", new { reason = "Lunch" })).StatusCode);
        var running = (await Json(await tech.GetAsync("/api/time/running"))).GetProperty("running");
        Assert.Equal("pause", running.GetProperty("source").GetString());
        Assert.Equal(wo, running.GetProperty("resumeWorkOrderId").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await tech.PostAsync("/api/time/resume", null)).StatusCode);
        Assert.Equal(wo, (await Json(await tech.GetAsync("/api/time/running"))).GetProperty("running").GetProperty("workOrderId").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await tech.PostAsync($"/api/wo/{wo}/stop", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tech.PostAsync("/api/day/out", null)).StatusCode);

        var time = (await Json(await admin.GetAsync($"/api/wo/{wo}"))).GetProperty("time").EnumerateArray().ToList();
        Assert.Equal(2, time.Count);
        Assert.All(time, t => Assert.Equal("clock", t.GetProperty("source").GetString()));
        Assert.Single((await Json(await admin.GetAsync("/api/day/team"))).EnumerateArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync("/api/day/team")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync("/api/inspections")).StatusCode);
    }
}
