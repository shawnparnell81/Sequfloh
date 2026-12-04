using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Torqd.Api.Projects;

namespace Torqd.Tests;

public class RollupMathTests
{
    static readonly DateTime T0 = new(2026, 11, 2, 13, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Crew_hours_are_worked_time_minus_pauses_times_crew_size()
    {
        var s = new CrewRow(Guid.NewGuid(), Guid.NewGuid(), null, T0, T0.AddHours(3), 30, 4, "Test Crew", null);
        Assert.Equal(10m, Rollup.CrewHours(s)); // (180 - 30) min = 2.5 h x 4
        Assert.Equal(0m, Rollup.CrewHours(s with { PausedMinutes = 500 }));
    }

    [Fact]
    public void Totals_add_crew_and_registered_hours_and_count_people_who_logged_time()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var wo = Guid.NewGuid();
        var time = new[]
        {
            new TimeRow(Guid.NewGuid(), a, "Test A", wo, null, T0, T0.AddHours(2), T0, "manual"),
            new TimeRow(Guid.NewGuid(), b, "Test B", wo, null, T0.AddHours(1), T0.AddHours(2.5), T0, "manual"),
            new TimeRow(Guid.NewGuid(), b, "Test B", wo, null, T0.AddHours(5), null, T0, "clock"), // running: not counted yet
        };
        var crew = new[] { new CrewRow(Guid.NewGuid(), wo, null, T0, T0.AddHours(1), 0, 3, null, null) };
        var r = Rollup.Compute(time, crew);
        Assert.Equal(3.5m, r.PeopleHours);
        Assert.Equal(3m, r.CrewHours);
        Assert.Equal(6.5m, r.TotalHours);
        Assert.Equal(2, r.Personnel);
        Assert.Equal(1, r.Running);
        Assert.Equal(T0, r.DateFrom);
        Assert.Equal(T0.AddHours(2.5), r.DateTo);

        var cut = Rollup.Compute(time, crew, T0.AddHours(1), T0.AddHours(2)); // period: entries cut to it, sessions must start in it
        Assert.Equal(2m, cut.PeopleHours);
        Assert.Equal(0m, cut.CrewHours);
    }

    [Fact]
    public void Money_follows_the_Sequfloh_rules()
    {
        var m = Rollup.Costs(6.5m, 42.555m, [(2m, 10.25m), (1m, null)], [15m]);
        Assert.Equal(276.61m, m.Labor);        // 6.5 x 42.555 = 276.6075, rounded to cents
        Assert.Equal(20.50m, m.Parts);         // a part with no unit cost adds nothing
        Assert.Equal(15m, m.Other);
        Assert.Equal(312.11m, m.Total);

        var noRate = Rollup.Costs(6.5m, null, [(2m, 10m)], []);
        Assert.Null(noRate.Labor);             // never guessed
        Assert.Equal(20m, noRate.Parts);
        Assert.Null(noRate.Total);             // no labor cost and no other cost: total stays blank
        Assert.Equal(20m, Rollup.Costs(6.5m, null, [(2m, 10m)], [0m]).Total);
    }
}

[Collection("db")]
public class ProjectsTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;
    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    static readonly DateTime Day = new(2026, 11, 2, 13, 0, 0, DateTimeKind.Utc);

    static async Task<Guid> Type(HttpClient c, string name, string prefix) =>
        (await Json(await c.PostAsJsonAsync("/api/wo-types", new { name, prefix, kind = "standard", color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();

    static async Task<Guid> Order(HttpClient c, Guid type, string title, Guid? projectId = null) =>
        (await Json(await c.PostAsJsonAsync("/api/wo", new { typeId = type, title, partId = (Guid?)null, customer = (string?)null, quantity = (int?)null, notes = (string?)null,
            signOffRequired = false, workInstructionId = (Guid?)null, validationFormId = (Guid?)null, parts = (object?)null, projectId }))).GetProperty("id").GetGuid();

    static async Task Time(HttpClient c, Guid? userId, Guid? wo, Guid? project, DateTime start, double hours)
    {
        var r = await c.PostAsJsonAsync("/api/time/entries", new { workOrderId = wo, projectId = project, activity = (string?)null, startedAt = start, endedAt = start.AddHours(hours), note = (string?)null, userId });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
    }

    static async Task<Guid> Person(HttpClient c, string name, string email, string[] perms)
    {
        var role = await Json(await c.PostAsJsonAsync("/api/roles", new { name = $"{name} role", permissions = perms }));
        var u = await Json(await c.PostAsJsonAsync("/api/users", new { displayName = name, email, isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" }));
        return u.GetProperty("id").GetGuid();
    }

    static object Report(string title, string scope, Guid? projectId = null, object[]? links = null, decimal? rate = null, DateTime? from = null, DateTime? to = null, Guid? typeId = null) => new
    {
        title, scope, projectId, includeProjectTime = true, periodStart = from, periodEnd = to, periodLabel = from is null ? null : "Test period", filterTypeId = typeId, filterLineId = (Guid?)null,
        links, supplier = "Test Supplier Co", supplierReference = (string?)null, workOrderNumber = (string?)null, partNumber = "TEST-P-1", partDescription = (string?)null,
        taskDescription = (string?)null, result = (string?)null, quantityInspected = 10, quantityBad = 2, hourlyRate = rate, discoveryMethod = (string?)null,
        supplierPartNumber = (string?)null, lotCodes = (string?)null, rootCause = (string?)null, correctiveAction = (string?)null, notes = (string?)null,
        sections = (string[]?)null, parts = (object[]?)null, costs = (object[]?)null,
    };

    [Fact]
    public async Task A_project_rolls_up_its_orders_project_time_and_crew_sessions()
    {
        var c = await app.SetupAdminAsync();
        var tech = await Person(c, "Test Tech", "tech@example.test", ["wo.view", "time.log"]);
        var type = await Type(c, "Test Std", "TS");
        var proj = (await Json(await c.PostAsJsonAsync("/api/projects", new { name = "Test Project Alpha", reference = (string?)null, customer = "Test Customer", description = (string?)null, notes = (string?)null }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/projects", new { name = "test project alpha" })).StatusCode); // names are unique

        var made = await Order(c, type, "Test made under project", proj);
        var loose = await Order(c, type, "Test added later");
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/projects/{proj}/work-orders", new { workOrderIds = new[] { loose } })).StatusCode);
        Assert.Equal(proj, (await Json(await c.GetAsync($"/api/wo/{made}"))).GetProperty("project").GetProperty("id").GetGuid());

        await Time(c, null, made, null, Day, 2);            // admin on an order
        await Time(c, tech, loose, null, Day, 1.5);         // tech on the other order
        await Time(c, null, null, proj, Day.AddHours(3), 1); // on the project itself
        Assert.Equal(HttpStatusCode.Created, (await c.PostAsJsonAsync("/api/crew-sessions", new { workOrderId = made, projectId = (Guid?)null, startedAt = Day, endedAt = Day.AddHours(2), pausedMinutes = 30, crewSize = 2, lead = "Test Crew", note = (string?)null })).StatusCode);

        var d = await Json(await c.GetAsync($"/api/projects/{proj}"));
        var t = d.GetProperty("totals");
        Assert.Equal(4.5m, t.GetProperty("peopleHours").GetDecimal());
        Assert.Equal(3m, t.GetProperty("crewHours").GetDecimal());
        Assert.Equal(7.5m, t.GetProperty("totalHours").GetDecimal());
        Assert.Equal(1m, t.GetProperty("projectHours").GetDecimal());
        Assert.Equal(2, t.GetProperty("personnel").GetInt32());
        Assert.Equal(2, d.GetProperty("orders").GetArrayLength());

        var del = await c.DeleteAsync($"/api/projects/{proj}");
        Assert.Equal(HttpStatusCode.Conflict, del.StatusCode);
        Assert.Contains("Close or cancel it instead", await del.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await c.DeleteAsync($"/api/wo/{made}")).StatusCode); // crew time keeps the order too
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"/api/projects/{proj}/cancel", new { reason = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/projects/{proj}/close", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync("/api/wo", new { typeId = type, title = "Test late", signOffRequired = false, projectId = proj })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/projects/{proj}/reopen", null)).StatusCode);

        var empty = (await Json(await c.PostAsJsonAsync("/api/projects", new { name = "Test Empty Project" }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/projects/{empty}")).StatusCode);
        var xlsx = await c.GetAsync($"/api/projects/{proj}/export");
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", xlsx.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task A_project_chargeback_includes_every_order_and_flags_time_changes()
    {
        var c = await app.SetupAdminAsync();
        var type = await Type(c, "Test Std", "TS");
        var proj = (await Json(await c.PostAsJsonAsync("/api/projects", new { name = "Test Project Beta" }))).GetProperty("id").GetGuid();
        var a = await Order(c, type, "Test A", proj);
        var b = await Order(c, type, "Test B", proj);
        await Time(c, null, a, null, Day, 2);
        await Time(c, null, b, null, Day.AddHours(3), 1);
        await c.PutAsJsonAsync($"/api/projects/{proj}/costs", new[] { new { description = "Test freight", amount = 25m, note = (string?)null } });

        var created = await c.PostAsJsonAsync("/api/chargebacks", Report("Test project chargeback", "project", proj, rate: 50m));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await Json(created)).GetProperty("id").GetGuid();
        var r = await Json(await c.GetAsync($"/api/chargebacks/{id}"));
        Assert.Equal(2, r.GetProperty("orders").GetArrayLength());
        Assert.Equal(3m, r.GetProperty("totalHours").GetDecimal());
        Assert.Equal(150m, r.GetProperty("laborCost").GetDecimal());
        Assert.Equal(25m, r.GetProperty("otherCost").GetDecimal()); // the project's cost lines come along
        Assert.Equal(175m, r.GetProperty("total").GetDecimal());
        Assert.Equal(1, r.GetProperty("personnel").GetInt32());
        Assert.False(r.GetProperty("stale").GetBoolean());
        Assert.Contains("signoff", r.GetProperty("sections").EnumerateArray().Select(x => x.GetString()));
        Assert.DoesNotContain("timelog", r.GetProperty("sections").EnumerateArray().Select(x => x.GetString()));

        // Time changes after saving: flagged until regenerated. A new order in the project comes in on regenerate.
        var later = await Order(c, type, "Test C", proj);
        await Time(c, null, later, null, Day.AddHours(5), 0.5);
        Assert.True((await Json(await c.GetAsync($"/api/chargebacks/{id}"))).GetProperty("stale").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/chargebacks/{id}/regenerate", null)).StatusCode);
        r = await Json(await c.GetAsync($"/api/chargebacks/{id}"));
        Assert.False(r.GetProperty("stale").GetBoolean());
        Assert.Equal(3, r.GetProperty("orders").GetArrayLength());
        Assert.Equal(3.5m, r.GetProperty("totalHours").GetDecimal());

        // Leave one order out: saved, re-totalled.
        var save = Report("Test project chargeback", "project", proj, links: [new { workOrderId = a, excluded = true }, new { workOrderId = b, excluded = false }, new { workOrderId = later, excluded = false }], rate: 50m);
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/chargebacks/{id}", save)).StatusCode);
        r = await Json(await c.GetAsync($"/api/chargebacks/{id}"));
        Assert.Equal(1.5m, r.GetProperty("totalHours").GetDecimal());
        Assert.Equal(75m, r.GetProperty("laborCost").GetDecimal());

        var xlsx = await c.GetAsync($"/api/chargebacks/{id}/export");
        Assert.Equal(HttpStatusCode.OK, xlsx.StatusCode);
        Assert.Contains("Chargeback 1", xlsx.Content.Headers.ContentDisposition?.FileNameStar ?? xlsx.Content.Headers.ContentDisposition?.FileName ?? "");

        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/chargebacks/{id}/cancel", new { reason = "Test cancel" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PutAsJsonAsync($"/api/chargebacks/{id}", save)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/chargebacks/{id}/reopen", null)).StatusCode);

        // Viewing, editing and deleting are separate permissions.
        await Person(c, "Test Viewer", "viewer@example.test", ["chargebacks.view", "chargebacks.edit"]);
        var v = app.Client();
        await v.PostAsJsonAsync("/api/auth/login", new { email = "viewer@example.test", password = "test-password-2" });
        Assert.Equal(HttpStatusCode.OK, (await v.GetAsync($"/api/chargebacks/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.DeleteAsync($"/api/chargebacks/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/chargebacks/{id}")).StatusCode);
    }

    [Fact]
    public async Task A_period_chargeback_counts_only_time_in_the_period_for_matching_orders()
    {
        var c = await app.SetupAdminAsync();
        var std = await Type(c, "Test Std", "TS");
        var other = await Type(c, "Test Other", "TO");
        var a = await Order(c, std, "Test in type");
        var b = await Order(c, other, "Test other type");
        await Time(c, null, a, null, Day, 2);                 // 13:00-15:00
        await Time(c, null, a, null, Day.AddDays(3), 1);      // outside the period
        await Time(c, null, b, null, Day.AddHours(3), 4);     // other type

        var created = await c.PostAsJsonAsync("/api/chargebacks", Report("Test week", "period", from: Day.AddHours(1), to: Day.AddDays(1), typeId: std));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var r = await Json(await c.GetAsync($"/api/chargebacks/{(await Json(created)).GetProperty("id").GetGuid()}"));
        Assert.Equal(1, r.GetProperty("orders").GetArrayLength());
        Assert.Equal(1m, r.GetProperty("totalHours").GetDecimal()); // cut to the period
        Assert.Equal(JsonValueKind.Null, r.GetProperty("laborCost").ValueKind); // no rate: blank, never guessed
        Assert.Equal(JsonValueKind.Null, r.GetProperty("total").ValueKind);

        var single = await c.PostAsJsonAsync("/api/chargebacks", Report("Test typed order", "wo"));
        Assert.Equal(HttpStatusCode.BadRequest, single.StatusCode); // needs a linked order or a typed number
    }
}
