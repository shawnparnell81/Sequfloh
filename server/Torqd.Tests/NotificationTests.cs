using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Torqd.Tests;

[Collection("db")]
public class NotificationTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    async Task<(HttpClient Client, Guid Id)> UserWith(HttpClient admin, string email, params string[] perms)
    {
        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test " + email, permissions = perms }));
        var user = await Json(await admin.PostAsJsonAsync("/api/users", new { displayName = "Test " + email, email, isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" }));
        var c = app.Client();
        await c.PostAsJsonAsync("/api/auth/login", new { email, password = "test-password-2" });
        return (c, user.GetProperty("id").GetGuid());
    }

    static async Task<List<(string Kind, string Title, string Link)>> Bell(HttpClient c, string today = "2026-06-01")
    {
        var r = await c.GetAsync($"/api/notifications?today={today}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await Json(r)).GetProperty("items").EnumerateArray()
            .Select(n => (n.GetProperty("kind").GetString()!, n.GetProperty("title").GetString()!, n.GetProperty("link").GetString()!)).ToList();
    }

    [Fact]
    public async Task Bell_shows_each_person_only_what_they_can_act_on()
    {
        var admin = await app.SetupAdminAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Client().GetAsync("/api/notifications")).StatusCode);

        var type = (await Json(await admin.PostAsJsonAsync("/api/wo-types", new { name = "Test Bell", prefix = "TB", kind = "standard", color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();
        var late = await Json(await admin.PostAsJsonAsync("/api/wo", new { typeId = type, title = "Test late order", signOffRequired = false, dueDate = "2026-05-01" }));
        var later = await Json(await admin.PostAsJsonAsync("/api/wo", new { typeId = type, title = "Test assigned order", signOffRequired = false, dueDate = "2026-07-01" }));
        await admin.PostAsJsonAsync("/api/wo", new { typeId = type, title = "Test unrelated order", signOffRequired = false });
        var lineId = (await Json(await admin.PostAsJsonAsync("/api/eng/lines", new { name = "Test Bell Line", isHidden = false }))).GetProperty("id").GetGuid();
        var partId = (await Json(await admin.PostAsJsonAsync("/api/eng/parts", new { productLineId = lineId, partNumber = "TEST-BELL", description = "Test part", drawingNumber = (string?)null, customer = (string?)null, notes = (string?)null }))).GetProperty("id").GetGuid();
        var ncr = await admin.PostAsJsonAsync("/api/ncr", new { partNumber = "TEST-BELL", found = "Test crack" });
        Assert.Equal(HttpStatusCode.Created, ncr.StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/inspections", new { partId, quantity = 1, reason = "Test", requestedDate = "2026-05-15", priority = "Normal", include8D = false })).StatusCode);

        var (worker, workerId) = await UserWith(admin, "bell-worker@example.test", "wo.view");
        var before = await Bell(worker);
        Assert.Contains(before, n => n.Title == $"{late.GetProperty("number").GetString()} is overdue");
        Assert.Contains(before, n => n.Kind == "overdue" && n.Link.StartsWith("/inspections/"));
        Assert.Equal(2, before.Count);
        await admin.PostAsJsonAsync($"/api/wo/{later.GetProperty("id").GetGuid()}/crew", new { userId = workerId });
        var mine = await Bell(worker);
        Assert.Contains(mine, n => n.Kind == "assigned" && n.Title == $"{later.GetProperty("number").GetString()} is assigned to you");
        Assert.Equal(3, mine.Count);
        var laterDay = await Bell(worker, "2026-07-02");
        Assert.Equal(3, laterDay.Count);
        Assert.All(laterDay, n => Assert.Equal("overdue", n.Kind));

        var all = await Bell(admin);
        Assert.Equal(["overdue", "overdue", "decision"], all.Select(n => n.Kind).ToArray());
        Assert.Contains(all, n => n.Title == $"{late.GetProperty("number").GetString()} is overdue");
        Assert.Contains(all, n => n.Kind == "overdue" && n.Link.StartsWith("/inspections/"));
        Assert.Contains(all, n => n.Kind == "decision" && n.Link.StartsWith("/m/ncr/"));
        Assert.DoesNotContain(all, n => n.Title.Contains("Test unrelated"));
    }
}
