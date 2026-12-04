using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Torqd.Tests;

[Collection("db")]
public class TimeScopeTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    async Task<(HttpClient Client, Guid UserId)> UserOn(HttpClient admin, string email, Guid roleId)
    {
        var made = await Json(await admin.PostAsJsonAsync("/api/users", new { displayName = "Test " + email, email, isActive = true, roleIds = new[] { roleId }, mustChangePassword = false, password = "test-password-2" }));
        var c = app.Client();
        (await c.PostAsJsonAsync("/api/auth/login", new { email, password = "test-password-2" })).EnsureSuccessStatusCode();
        return (c, made.GetProperty("id").GetGuid());
    }

    async Task<(HttpClient Client, Guid UserId)> Manager(HttpClient admin, string email, string[] perms, params Guid[] timeRoles)
    {
        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test " + email, permissions = perms, timeManagedRoleIds = timeRoles }));
        return await UserOn(admin, email, role.GetProperty("id").GetGuid());
    }

    static async Task<Guid> AddTime(HttpClient c, Guid userId, DateTime start, double hours, Guid? wo = null)
    {
        var r = await c.PostAsJsonAsync("/api/time/entries", new { workOrderId = wo, activity = wo is null ? "Test work" : null, startedAt = start, endedAt = start.AddHours(hours), note = (string?)null, userId });
        r.EnsureSuccessStatusCode();
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    static List<Guid> UsersOn(JsonElement list) => list.EnumerateArray().Select(x => x.GetProperty("userId").GetGuid()).Distinct().ToList();

    [Fact]
    public async Task Role_saves_the_roles_it_can_manage_time_for()
    {
        var admin = await app.SetupAdminAsync();
        var eng = (await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test Engineer", permissions = new[] { "time.log" } }))).GetProperty("id").GetGuid();
        var qlt = (await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test Quality Lab Tech", permissions = new[] { "time.log" } }))).GetProperty("id").GetGuid();
        var wvt = (await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test Warranty Validation Tech", permissions = new[] { "time.log" } }))).GetProperty("id").GetGuid();
        var em = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test Engineering Manager", permissions = new[] { "time.log" }, timeManagedRoleIds = new[] { eng } }));
        var id = em.GetProperty("id").GetGuid();
        var got = await Json(await admin.GetAsync($"/api/roles/{id}"));
        Assert.Equal(eng, got.GetProperty("timeManagedRoleIds")[0].GetGuid());

        var qm = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test Quality Manager", permissions = new[] { "time.log" }, timeManagedRoleIds = new[] { qlt, wvt } }));
        var qmGot = await Json(await admin.GetAsync($"/api/roles/{qm.GetProperty("id").GetGuid()}"));
        var scoped = qmGot.GetProperty("timeManagedRoleIds").EnumerateArray().Select(x => x.GetGuid()).ToHashSet();
        Assert.Equal(2, scoped.Count);
        Assert.Contains(qlt, scoped);
        Assert.Contains(wvt, scoped);

        (await admin.PutAsJsonAsync($"/api/roles/{id}", new { name = "Test Engineering Manager", permissions = new[] { "time.log" }, timeManagedRoleIds = Array.Empty<Guid>() })).EnsureSuccessStatusCode();
        got = await Json(await admin.GetAsync($"/api/roles/{id}"));
        Assert.Equal(0, got.GetProperty("timeManagedRoleIds").GetArrayLength());
    }

    [Fact]
    public async Task Engineering_manager_sees_and_manages_engineers_not_quality_lab_techs()
    {
        var admin = await app.SetupAdminAsync();
        var techPerms = new[] { "time.log", "wo.view" };
        var engRole = (await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test Engineer", permissions = techPerms }))).GetProperty("id").GetGuid();
        var qltRole = (await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test Quality Lab Tech", permissions = techPerms }))).GetProperty("id").GetGuid();
        var wvtRole = (await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test Warranty Validation Tech", permissions = techPerms }))).GetProperty("id").GetGuid();
        var mgrPerms = new[] { "time.log", "wo.view", "reports.view" };
        var (em, emId) = await Manager(admin, "em@example.test", mgrPerms, engRole);
        var (qm, qmId) = await Manager(admin, "qm@example.test", mgrPerms, qltRole, wvtRole);
        var (engineer, engineerId) = await UserOn(admin, "engineer@example.test", engRole);
        var (qlt, qltId) = await UserOn(admin, "qlt@example.test", qltRole);
        var (_, wvtId) = await UserOn(admin, "wvt@example.test", wvtRole);

        var day = DateTime.UtcNow.Date.AddDays(-1).AddHours(8);
        await AddTime(admin, engineerId, day, 2);
        await AddTime(admin, qltId, day.AddHours(3), 2);
        await AddTime(admin, wvtId, day.AddHours(6), 1);
        await AddTime(admin, emId, day.AddHours(9), 1);
        await AddTime(admin, qmId, day.AddHours(12), 1);

        var emMe = await Json(await em.GetAsync("/api/me"));
        Assert.True(emMe.GetProperty("canManageTeamTime").GetBoolean());
        Assert.DoesNotContain("time.manage", emMe.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()));

        var emPeople = (await Json(await em.GetAsync("/api/time/people"))).EnumerateArray().Select(p => p.GetProperty("id").GetGuid()).ToList();
        Assert.Contains(engineerId, emPeople);
        Assert.DoesNotContain(qltId, emPeople);
        Assert.DoesNotContain(wvtId, emPeople);

        var emAll = UsersOn(await Json(await em.GetAsync("/api/time/entries?from=2000-01-01&to=2100-01-01")));
        Assert.Contains(engineerId, emAll);
        Assert.Contains(emId, emAll);
        Assert.DoesNotContain(qltId, emAll);
        Assert.DoesNotContain(wvtId, emAll);

        Assert.Equal(HttpStatusCode.OK, (await em.GetAsync($"/api/time/entries?userId={engineerId}&from=2000-01-01&to=2100-01-01")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await em.GetAsync($"/api/time/entries?userId={qltId}&from=2000-01-01&to=2100-01-01")).StatusCode);

        var engEntry = (await Json(await em.GetAsync($"/api/time/entries?userId={engineerId}&from=2000-01-01&to=2100-01-01")))[0].GetProperty("id").GetGuid();
        var qltEntry = (await Json(await admin.GetAsync($"/api/time/entries?userId={qltId}&from=2000-01-01&to=2100-01-01")))[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await em.PutAsJsonAsync($"/api/time/entries/{engEntry}", new { activity = "Test work", startedAt = day, endedAt = day.AddHours(2.5), note = (string?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await em.PutAsJsonAsync($"/api/time/entries/{qltEntry}", new { activity = "Test work", startedAt = day.AddHours(3), endedAt = day.AddHours(5), note = (string?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await em.DeleteAsync($"/api/time/entries/{qltEntry}")).StatusCode);

        var qmAll = UsersOn(await Json(await qm.GetAsync("/api/time/entries?from=2000-01-01&to=2100-01-01")));
        Assert.Contains(qltId, qmAll);
        Assert.Contains(wvtId, qmAll);
        Assert.Contains(qmId, qmAll);
        Assert.DoesNotContain(engineerId, qmAll);
        Assert.Equal(HttpStatusCode.Forbidden, (await qm.GetAsync($"/api/time/entries?userId={engineerId}&from=2000-01-01&to=2100-01-01")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await qm.PutAsJsonAsync($"/api/time/entries/{engEntry}", new { activity = "Test work", startedAt = day, endedAt = day.AddHours(2), note = (string?)null })).StatusCode);

        var engEntries = UsersOn(await Json(await engineer.GetAsync("/api/time/entries?from=2000-01-01&to=2100-01-01")));
        Assert.Equal(new[] { engineerId }, engEntries);
        Assert.Equal(HttpStatusCode.Forbidden, (await engineer.GetAsync("/api/day/team")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await engineer.PostAsJsonAsync("/api/time/clock/start", new { activity = "Test own clock" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await engineer.PostAsync("/api/time/clock/stop", null)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await qlt.PostAsync("/api/day/in", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await engineer.PostAsync("/api/day/in", null)).StatusCode);
        var emDay = (await Json(await em.GetAsync("/api/day/team"))).EnumerateArray().Select(x => x.GetProperty("userId").GetGuid()).ToList();
        Assert.Contains(engineerId, emDay);
        Assert.DoesNotContain(qltId, emDay);
        var qmDay = (await Json(await qm.GetAsync("/api/day/team"))).EnumerateArray().Select(x => x.GetProperty("userId").GetGuid()).ToList();
        Assert.Contains(qltId, qmDay);
        Assert.DoesNotContain(engineerId, qmDay);

        var laterId = await AddTime(admin, engineerId, day.AddHours(14), 1);
        var corrRes = await engineer.PostAsJsonAsync($"/api/time/entries/{laterId}/corrections", new { startedAt = day.AddHours(14), endedAt = day.AddHours(15.5), reason = "Test: forgot the real end" });
        corrRes.EnsureSuccessStatusCode();
        var corrId = (await Json(corrRes)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Forbidden, (await qm.PostAsJsonAsync($"/api/time/corrections/{corrId}/approve", new { note = (string?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await em.PostAsJsonAsync($"/api/time/corrections/{corrId}/approve", new { note = (string?)null })).StatusCode);

        var adminAll = UsersOn(await Json(await admin.GetAsync("/api/time/entries?from=2000-01-01&to=2100-01-01")));
        Assert.Contains(engineerId, adminAll);
        Assert.Contains(qltId, adminAll);
        Assert.Contains(wvtId, adminAll);
    }

    [Fact]
    public async Task Time_reports_are_scoped_and_work_order_report_hours_stay_whole()
    {
        var admin = await app.SetupAdminAsync();
        var engRole = (await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test Engineer", permissions = new[] { "time.log", "wo.view", "reports.view" } }))).GetProperty("id").GetGuid();
        var qltRole = (await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test Quality Lab Tech", permissions = new[] { "time.log", "wo.view", "reports.view" } }))).GetProperty("id").GetGuid();
        var (em, _) = await Manager(admin, "em@example.test", ["time.log", "wo.view", "reports.view"], engRole);
        var (qm, _) = await Manager(admin, "qm@example.test", ["time.log", "wo.view", "reports.view"], qltRole);
        var (_, engineerId) = await UserOn(admin, "engineer@example.test", engRole);
        var (_, qltId) = await UserOn(admin, "qlt@example.test", qltRole);

        var type = (await Json(await admin.PostAsJsonAsync("/api/wo-types", new { name = "Test Repair", prefix = "TR", kind = "standard", color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();
        var wo = (await Json(await admin.PostAsJsonAsync("/api/wo", new { typeId = type, title = "Test scoped hours", partId = (Guid?)null, customer = (string?)null, quantity = (int?)null, notes = (string?)null, signOffRequired = false, workInstructionId = (Guid?)null, validationFormId = (Guid?)null, parts = (object?)null }))).GetProperty("id").GetGuid();
        var start = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = start.AddMonths(1);
        var raw = DateTime.UtcNow.AddDays(-1);
        var day = (raw < start || raw >= end ? start : raw.Date).AddHours(8);
        await AddTime(admin, engineerId, day, 2, wo);
        await AddTime(admin, qltId, day.AddHours(3), 3, wo);

        object Body(string kind) => new { kind, title = "Test report", periodStart = start, periodEnd = end, periodLabel = "Test month", timeZone = "UTC", filterTypeId = (Guid?)null, filterLineId = (Guid?)null, filterProjectId = (Guid?)null, filterUserId = (Guid?)null, filterStatus = (string?)null, notes = (string?)null, sections = (string[]?)null };
        var timeId = (await Json(await admin.PostAsJsonAsync("/api/reports", Body("time")))).GetProperty("id").GetGuid();
        var woId = (await Json(await admin.PostAsJsonAsync("/api/reports", Body("wo")))).GetProperty("id").GetGuid();

        decimal PeopleHours(JsonElement report) =>
            report.GetProperty("data").GetProperty("summary").EnumerateArray().First(k => k.GetProperty("label").GetString() == "Registered people hours").GetProperty("value").GetDecimal();

        Assert.Equal(2m, PeopleHours(await Json(await em.GetAsync($"/api/reports/{timeId}"))));
        Assert.Equal(3m, PeopleHours(await Json(await qm.GetAsync($"/api/reports/{timeId}"))));
        Assert.Equal(5m, PeopleHours(await Json(await admin.GetAsync($"/api/reports/{timeId}"))));

        var woHours = (await Json(await qm.GetAsync($"/api/reports/{woId}"))).GetProperty("data").GetProperty("orders")[0].GetProperty("people").GetDecimal();
        Assert.Equal(5m, woHours);

        var woDetail = await Json(await qm.GetAsync($"/api/wo/{wo}"));
        var seen = woDetail.GetProperty("time").EnumerateArray().Select(t => t.GetProperty("userId").GetGuid()).ToList();
        Assert.Contains(qltId, seen);
        Assert.DoesNotContain(engineerId, seen);
    }
}
