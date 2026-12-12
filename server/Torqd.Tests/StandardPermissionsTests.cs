using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Torqd.Api.Domain;

namespace Torqd.Tests;

/// <summary>Everyday QMS work is granted to every signed-in person. Deletes, approvals and NetSuite stay controlled.</summary>
[Collection("db")]
public class StandardPermissionsTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    async Task<HttpClient> UserWith(HttpClient admin, string email, params string[] perms)
    {
        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test " + email, permissions = perms }));
        await admin.PostAsJsonAsync("/api/users", new { displayName = "Test " + email, email, isActive = true, roleIds = new[] { Id(role) }, mustChangePassword = false, password = "test-password-2" });
        var c = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/auth/login", new { email, password = "test-password-2" })).StatusCode);
        return c;
    }

    async Task<Guid> PartAsync(HttpClient admin)
    {
        var line = Id(await Json(await admin.PostAsJsonAsync("/api/eng/lines", new { name = "Test Standard Line", isHidden = false })));
        return Id(await Json(await admin.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = "TEST-STD-1", description = "Test rotor" })));
    }

    [Fact]
    public void Thirty_two_standard_keys_stay_in_the_catalog_keys_and_off_the_screen_list()
    {
        Assert.Equal(32, Permissions.Standard.Count);
        Assert.All(Permissions.Standard, k => Assert.Contains(k, Permissions.Keys));
        Assert.Contains(Permissions.InspDelete, Permissions.Keys);
        Assert.DoesNotContain(Permissions.InspDelete, Permissions.Standard);
        Assert.Contains(Permissions.ErpView, Permissions.HiddenFromCatalog);
        Assert.Contains(Permissions.ErpManage, Permissions.HiddenFromCatalog);
        Assert.Equal(34, Permissions.HiddenFromCatalog.Count);
    }

    [Fact]
    public async Task A_person_with_no_roles_can_view_and_create_an_ncr_and_a_planning_record_but_not_delete_or_approve()
    {
        var admin = await app.SetupAdminAsync();
        var part = await PartAsync(admin);
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/users", new { displayName = "Test plain", email = "plain@example.test", isActive = true, roleIds = Array.Empty<Guid>(), mustChangePassword = false, password = "test-password-2" })).StatusCode);
        var plain = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await plain.PostAsJsonAsync("/api/auth/login", new { email = "plain@example.test", password = "test-password-2" })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await plain.GetAsync("/api/ncr")).StatusCode);
        var ncr = await plain.PostAsJsonAsync("/api/ncr", new { partId = part, quantityAffected = 1, found = "Test crack" });
        Assert.Equal(HttpStatusCode.Created, ncr.StatusCode);
        var ncrId = Id(await Json(ncr));
        Assert.Equal(HttpStatusCode.Forbidden, (await plain.DeleteAsync($"/api/ncr/{ncrId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await plain.PostAsJsonAsync($"/api/ncr/{ncrId}/decision", new { repairable = "Yes" })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await plain.GetAsync("/api/apqp")).StatusCode);
        var plan = await plain.PostAsJsonAsync("/api/apqp", new { title = "Test launch" });
        Assert.Equal(HttpStatusCode.Created, plan.StatusCode);
        var planId = Id(await Json(plan));
        Assert.Equal(HttpStatusCode.Forbidden, (await plain.DeleteAsync($"/api/apqp/{planId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await plain.PostAsJsonAsync($"/api/apqp/{planId}/status", new { status = "Cancelled", reason = "Test" })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/ncr/{ncrId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/apqp/{planId}")).StatusCode);
    }

    [Fact]
    public async Task Deletes_of_inspections_planning_lines_and_capa_actions_need_their_own_permission()
    {
        var admin = await app.SetupAdminAsync();
        var part = await PartAsync(admin);
        var plain = await UserWith(admin, "plain.delete@example.test");

        var ir = await plain.PostAsJsonAsync("/api/inspections", new { partId = part, quantity = 1, reason = "Test", priority = "Normal", include8D = false });
        Assert.Equal(HttpStatusCode.Created, ir.StatusCode);
        var irId = Id(await Json(ir));
        Assert.Equal(HttpStatusCode.Forbidden, (await plain.DeleteAsync($"/api/inspections/{irId}")).StatusCode);
        var insp = await UserWith(admin, "insp.delete@example.test", "inspections.delete");
        Assert.Equal(HttpStatusCode.NoContent, (await insp.DeleteAsync($"/api/inspections/{irId}")).StatusCode);

        var pf = Id(await Json(await plain.PostAsJsonAsync("/api/pfmea", new { title = "Test PFMEA", partId = part })));
        var line = Id(await Json(await plain.PostAsJsonAsync($"/api/pfmea/{pf}/lines", new { processStep = "OP20", failureMode = "Thin wall", effect = "Test effect", severity = 4, classification = "none", cause = "Test cause", occurrence = 3, detection = 2 })));
        Assert.Equal(HttpStatusCode.Forbidden, (await plain.DeleteAsync($"/api/pfmea/{pf}/lines/{line}")).StatusCode);

        var cp = Id(await Json(await plain.PostAsJsonAsync("/api/control-plans", new { title = "Test CP", partId = part, phase = "Production" })));
        var cpLine = Id(await Json(await plain.PostAsJsonAsync($"/api/control-plans/{cp}/lines", new { operationNo = "20", processStep = "Turn", characteristic = "OD", specification = "10 mm", measurementMethod = "Caliper", sampleSize = "5", frequency = "Hourly", reactionPlan = "Stop" })));
        Assert.Equal(HttpStatusCode.Forbidden, (await plain.DeleteAsync($"/api/control-plans/{cp}/lines/{cpLine}")).StatusCode);

        var planner = await UserWith(admin, "planner.delete@example.test", "planning.delete");
        Assert.Equal(HttpStatusCode.NoContent, (await planner.DeleteAsync($"/api/pfmea/{pf}/lines/{line}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await planner.DeleteAsync($"/api/control-plans/{cp}/lines/{cpLine}")).StatusCode);

        var capa = Id(await Json(await plain.PostAsJsonAsync("/api/capa", new { title = "Test action delete" })));
        var action = Id(await Json(await plain.PostAsJsonAsync($"/api/capa/{capa}/actions", new { kind = "Corrective", description = "Test the gauge" })));
        Assert.Equal(HttpStatusCode.Forbidden, (await plain.DeleteAsync($"/api/capa/{capa}/actions/{action}")).StatusCode);
        var closer = await UserWith(admin, "capa.delete@example.test", "capa.delete");
        Assert.Equal(HttpStatusCode.NoContent, (await closer.DeleteAsync($"/api/capa/{capa}/actions/{action}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await plain.DeleteAsync($"/api/capa/{capa}")).StatusCode);
    }

    [Fact]
    public async Task Saving_a_role_keeps_hidden_standard_rows_and_still_accepts_those_keys()
    {
        var admin = await app.SetupAdminAsync();
        var made = await admin.PostAsJsonAsync("/api/roles", new { name = "Test Keep", permissions = new[] { "ncr.view", "ncr.delete", "erp.view", "users.view" } });
        Assert.Equal(HttpStatusCode.Created, made.StatusCode);
        var id = Id(await Json(made));

        var put = await admin.PutAsJsonAsync($"/api/roles/{id}", new { name = "Test Keep", permissions = new[] { "users.view", "ncr.decide" } });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var stored = (await Json(await admin.GetAsync($"/api/roles/{id}"))).GetProperty("permissions").EnumerateArray().Select(p => p.GetString()).ToHashSet();
        Assert.Contains("ncr.view", stored);
        Assert.Contains("erp.view", stored);
        Assert.Contains("users.view", stored);
        Assert.Contains("ncr.decide", stored);
        Assert.DoesNotContain("ncr.delete", stored);

        var catalog = (await Json(await admin.GetAsync("/api/permissions"))).EnumerateArray().Select(p => p.GetProperty("key").GetString()).ToHashSet();
        Assert.Equal(Permissions.Catalog.Count - Permissions.HiddenFromCatalog.Count, catalog.Count);
        Assert.DoesNotContain("ncr.view", catalog);
        Assert.DoesNotContain("erp.view", catalog);
        Assert.DoesNotContain("erp.manage", catalog);
        Assert.Contains("inspections.delete", catalog);
        Assert.Contains("ncr.delete", catalog);
        Assert.Contains("planning.delete", catalog);
        Assert.Contains("capa.delete", catalog);
    }
}
