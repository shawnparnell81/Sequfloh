using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Torqd.Tests;

[Collection("db")]
public class FaiCloseTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    static async Task<Guid> Type(HttpClient c, string name, string prefix, string kind)
    {
        var r = await c.PostAsJsonAsync("/api/wo-types", new { name, prefix, kind, color = "orange", isActive = true, nextNumber = 1 });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    static async Task<Guid> Order(HttpClient c, Guid typeId, string title)
    {
        var r = await c.PostAsJsonAsync("/api/wo", new { typeId, title, partId = (Guid?)null, customer = (string?)null, quantity = (int?)null, notes = (string?)null, signOffRequired = false, workInstructionId = (Guid?)null, validationFormId = (Guid?)null, parts = (object[]?)null });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    async Task<HttpClient> UserWith(HttpClient admin, string email, params string[] perms)
    {
        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test " + email, permissions = perms }));
        await admin.PostAsJsonAsync("/api/users", new { displayName = "Test " + email, email, isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" });
        var c = app.Client();
        await c.PostAsJsonAsync("/api/auth/login", new { email, password = "test-password-2" });
        return c;
    }

    static Task<HttpResponseMessage> Close(HttpClient c, Guid id, string? result, string? concession = null, string? note = null) =>
        c.PostAsJsonAsync($"/api/wo/{id}/close", new { reason = note, faiResult = result, concessionReason = concession });

    static async Task<JsonElement> Detail(HttpClient c, Guid id) => await Json(await c.GetAsync($"/api/wo/{id}"));

    [Fact]
    public async Task An_FAI_order_cannot_close_without_a_pass_or_fail()
    {
        var admin = await app.SetupAdminAsync();
        var id = await Order(admin, await Type(admin, "Test FAI", "TF", "fai"), "Test FAI order");
        Assert.Equal(HttpStatusCode.BadRequest, (await Close(admin, id, null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Close(admin, id, "Maybe")).StatusCode);
        Assert.Equal("New", (await Detail(admin, id)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_pass_closes_right_away_and_records_the_result()
    {
        var admin = await app.SetupAdminAsync();
        var id = await Order(admin, await Type(admin, "Test FAI", "TF", "fai"), "Test FAI order");
        Assert.Equal(HttpStatusCode.OK, (await Close(admin, id, "Pass", null, "Test all good")).StatusCode);
        var d = await Detail(admin, id);
        Assert.Equal("Closed", d.GetProperty("status").GetString());
        Assert.Equal("Pass", d.GetProperty("faiResult").GetString());
        Assert.Equal("Pass", d.GetProperty("faiDisposition").GetString());
        Assert.Equal("Test Admin", d.GetProperty("faiResultByName").GetString()![..10]);
        Assert.NotEqual(JsonValueKind.Null, d.GetProperty("faiResultAt").ValueKind);
        // A concession reason has no place on a pass.
        var id2 = await Order(admin, await Type(admin, "Test FAI Two", "T2", "fai"), "Test FAI order two");
        Assert.Equal(HttpStatusCode.BadRequest, (await Close(admin, id2, "Pass", "Paint thickness", "Test")).StatusCode);
    }

    [Fact]
    public async Task A_fail_passes_with_concession_only_for_paint_thickness_or_hardware_code_with_a_note()
    {
        var admin = await app.SetupAdminAsync();
        var tech = await UserWith(admin, "tech@example.test", "wo.view", "wo.work", "wo.close");
        var type = await Type(admin, "Test FAI", "TF", "fai");

        var paint = await Order(admin, type, "Test paint");
        Assert.Equal(HttpStatusCode.BadRequest, (await Close(tech, paint, "Fail", "Paint thickness")).StatusCode); // note required
        Assert.Equal(HttpStatusCode.BadRequest, (await Close(tech, paint, "Fail", "Dimensions", "Test note")).StatusCode); // not an allowed reason
        Assert.Equal("New", (await Detail(admin, paint)).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.OK, (await Close(tech, paint, "Fail", "paint thickness", "Test paint is thin but within spec")).StatusCode);
        var d = await Detail(admin, paint);
        Assert.Equal("Closed", d.GetProperty("status").GetString());
        Assert.Equal("Fail", d.GetProperty("faiResult").GetString());
        Assert.Equal("Pass with concession", d.GetProperty("faiDisposition").GetString());
        Assert.Equal("Paint thickness", d.GetProperty("faiConcessionReason").GetString());
        Assert.Equal("Test paint is thin but within spec", d.GetProperty("faiResultNote").GetString());

        var hw = await Order(admin, type, "Test hardware");
        Assert.Equal(HttpStatusCode.OK, (await Close(tech, hw, "Fail", "Hardware code", "Test code differs")).StatusCode);
        Assert.Equal("Hardware code", (await Detail(admin, hw)).GetProperty("faiConcessionReason").GetString());
    }

    [Fact]
    public async Task Any_other_fail_goes_to_engineering_review_and_does_not_close()
    {
        var admin = await app.SetupAdminAsync();
        var tech = await UserWith(admin, "tech@example.test", "wo.view", "wo.work", "wo.close");
        var id = await Order(admin, await Type(admin, "Test FAI", "TF", "fai"), "Test fail");
        Assert.Equal(HttpStatusCode.OK, (await Close(tech, id, "Fail", null, "Test out of tolerance")).StatusCode);
        var d = await Detail(admin, id);
        Assert.Equal("FAI review", d.GetProperty("status").GetString());
        Assert.Equal("Pending review", d.GetProperty("faiDisposition").GetString());
        Assert.Equal(JsonValueKind.Null, d.GetProperty("closedAt").ValueKind);
        var list = await Json(await tech.GetAsync("/api/wo/fai-review"));
        Assert.Equal(1, list.GetArrayLength());
        Assert.Equal(id, list[0].GetProperty("id").GetGuid());
        // The order is no longer open for work, and can't be closed again by the tech.
        Assert.Equal(HttpStatusCode.Conflict, (await Close(tech, id, "Pass")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await tech.PostAsync($"/api/wo/{id}/start", null)).StatusCode);
    }

    [Fact]
    public async Task Only_a_reviewer_decides_and_a_note_is_required()
    {
        var admin = await app.SetupAdminAsync();
        var tech = await UserWith(admin, "tech@example.test", "wo.view", "wo.work", "wo.close");
        var eng = await UserWith(admin, "eng@example.test", "wo.view", "fai.review");
        var type = await Type(admin, "Test FAI", "TF", "fai");
        var a = await Order(admin, type, "Test A");
        var b = await Order(admin, type, "Test B");
        await Close(tech, a, "Fail"); await Close(tech, b, "Fail");

        Assert.Equal(HttpStatusCode.Forbidden, (await tech.PostAsJsonAsync($"/api/wo/{a}/fai-decision", new { decision = "concession", note = "Test" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await eng.PostAsJsonAsync($"/api/wo/{a}/fai-decision", new { decision = "concession", note = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await eng.PostAsJsonAsync($"/api/wo/{a}/fai-decision", new { decision = "maybe", note = "Test" })).StatusCode);

        // Pass with concession closes it, recording the reviewer, time and note.
        Assert.Equal(HttpStatusCode.OK, (await eng.PostAsJsonAsync($"/api/wo/{a}/fai-decision", new { decision = "concession", note = "Test accepted by engineering" })).StatusCode);
        var d = await Detail(admin, a);
        Assert.Equal("Closed", d.GetProperty("status").GetString());
        Assert.Equal("Pass with concession", d.GetProperty("faiDisposition").GetString());
        Assert.Equal("Fail", d.GetProperty("faiResult").GetString());
        Assert.Equal("Test eng@example.test", d.GetProperty("faiDecidedByName").GetString());
        Assert.Equal("Test accepted by engineering", d.GetProperty("faiDecisionNote").GetString());
        Assert.NotEqual(JsonValueKind.Null, d.GetProperty("faiDecidedAt").ValueKind);
        Assert.NotEqual(JsonValueKind.Null, d.GetProperty("closedAt").ValueKind);

        // Not accepted keeps it visible as its own status with the note; it stays on the list.
        Assert.Equal(HttpStatusCode.OK, (await eng.PostAsJsonAsync($"/api/wo/{b}/fai-decision", new { decision = "not-accepted", note = "Test rejected" })).StatusCode);
        d = await Detail(admin, b);
        Assert.Equal("FAI not accepted", d.GetProperty("status").GetString());
        Assert.Equal("Not accepted", d.GetProperty("faiDisposition").GetString());
        Assert.Equal("Test rejected", d.GetProperty("faiDecisionNote").GetString());
        var list = await Json(await eng.GetAsync("/api/wo/fai-review"));
        Assert.Equal(1, list.GetArrayLength());
        Assert.Equal("FAI not accepted", list[0].GetProperty("status").GetString());

        // A decided order can't be decided again.
        Assert.Equal(HttpStatusCode.Conflict, (await eng.PostAsJsonAsync($"/api/wo/{a}/fai-decision", new { decision = "not-accepted", note = "Test" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await eng.PostAsJsonAsync($"/api/wo/{b}/fai-decision", new { decision = "concession", note = "Test" })).StatusCode);
    }

    [Fact]
    public async Task Reopening_clears_the_FAI_result_so_it_must_be_picked_again()
    {
        var admin = await app.SetupAdminAsync();
        var id = await Order(admin, await Type(admin, "Test FAI", "TF", "fai"), "Test reopen");
        await Close(admin, id, "Pass");
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/wo/{id}/reopen", null)).StatusCode);
        var d = await Detail(admin, id);
        Assert.Equal(JsonValueKind.Null, d.GetProperty("faiResult").ValueKind);
        Assert.Equal(HttpStatusCode.BadRequest, (await Close(admin, id, null)).StatusCode);
    }

    [Fact]
    public async Task Other_work_order_types_close_as_before_and_the_new_permission_is_in_the_catalog()
    {
        var admin = await app.SetupAdminAsync();
        var id = await Order(admin, await Type(admin, "Test Rework", "TW", "standard"), "Test rework");
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/wo/{id}/close", new { reason = "Test done" })).StatusCode);
        var d = await Detail(admin, id);
        Assert.Equal("Closed", d.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, d.GetProperty("faiResult").ValueKind);
        var perms = await Json(await admin.GetAsync("/api/permissions"));
        Assert.Contains(perms.EnumerateArray(), p => p.GetProperty("key").GetString() == "fai.review");
    }
}
