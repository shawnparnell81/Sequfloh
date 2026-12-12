using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Torqd.Api.Data;
using Torqd.Api.Endpoints;

namespace Torqd.Tests;

[Collection("db")]
public class ModuleBuildTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    async Task SeedLists()
    {
        using var scope = app.Services.CreateScope();
        await DropdownListEndpoints.SeedAsync(scope.ServiceProvider.GetRequiredService<TorqdDb>());
    }

    static async Task<Guid> LineAndPart(HttpClient c, string line, string pn)
    {
        var lineId = (await Json(await c.PostAsJsonAsync("/api/eng/lines", new { name = line, isHidden = false }))).GetProperty("id").GetGuid();
        return (await Json(await c.PostAsJsonAsync("/api/eng/parts", new { productLineId = lineId, partNumber = pn, description = "Test part", drawingNumber = (string?)null, customer = (string?)null, notes = (string?)null }))).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Sites_start_empty_and_do_not_limit_access()
    {
        var admin = await app.SetupAdminAsync();
        Assert.Empty((await Json(await admin.GetAsync("/api/sites"))).EnumerateArray());
        var site = await Json(await admin.PostAsJsonAsync("/api/sites", new { name = "Test Plant", isMain = true }));
        var id = site.GetProperty("id").GetGuid();
        var me = await Json(await admin.GetAsync("/api/me"));
        Assert.Equal(JsonValueKind.Null, (await Json(await admin.GetAsync($"/api/users/{me.GetProperty("id").GetGuid()}"))).GetProperty("siteId").ValueKind);

        var role = (await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test Site Role", permissions = new[] { "wo.view", "wo.create" } }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/users", new { displayName = "Test Site User", email = "site.user@example.test", isActive = true, roleIds = new[] { role }, mustChangePassword = false, password = "test-password-2", siteId = id })).StatusCode);
        var user = (await Json(await admin.GetAsync("/api/users"))).EnumerateArray().Single(u => u.GetProperty("email").GetString() == "site.user@example.test");
        Assert.Equal("Test Plant", user.GetProperty("siteName").GetString());

        var other = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await other.PostAsJsonAsync("/api/auth/login", new { email = "site.user@example.test", password = "test-password-2" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await other.GetAsync("/api/wo")).StatusCode);

        var userId = user.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/users/{userId}", new { displayName = "Test Site User", email = "site.user@example.test", isActive = true, roleIds = new[] { role } })).StatusCode);
        Assert.Equal(id, (await Json(await admin.GetAsync($"/api/users/{userId}"))).GetProperty("siteId").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/users/{userId}", new { displayName = "Test Site User", email = "site.user@example.test", isActive = true, roleIds = new[] { role }, siteId = (Guid?)null })).StatusCode);
        Assert.Equal(JsonValueKind.Null, (await Json(await admin.GetAsync($"/api/users/{userId}"))).GetProperty("siteId").ValueKind);

        var type = (await Json(await admin.PostAsJsonAsync("/api/wo-types", new { name = "Test Standard", prefix = "TS", kind = "standard", color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();
        var wo = await Json(await admin.GetAsync($"/api/wo/{(await Json(await admin.PostAsJsonAsync("/api/wo", new { typeId = type, title = "Test order", signOffRequired = false }))).GetProperty("id").GetGuid()}"));
        Assert.Equal(JsonValueKind.Null, wo.GetProperty("siteId").ValueKind);
        Assert.Equal(JsonValueKind.Null, wo.GetProperty("siteName").ValueKind);
    }

    [Fact]
    public async Task Aql_report_leaves_numbers_blank_and_a_reject_can_open_an_ncr()
    {
        var c = await app.SetupAdminAsync();
        await SeedLists();
        var part = await LineAndPart(c, "Test Line", "TEST-AQL");
        var made = await Json(await c.PostAsJsonAsync("/api/inspections", new { partId = part, quantity = 40, reason = "Sample", priority = "Normal", include8D = false, inspectionType = "AQL sampling" }));
        Assert.StartsWith("IR-", made.GetProperty("number").GetString());
        var id = made.GetProperty("id").GetGuid();
        var detail = await Json(await c.GetAsync($"/api/inspections/{id}"));
        Assert.True(detail.GetProperty("aql").GetBoolean());
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("report").GetProperty("sampleSize").ValueKind);
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("report").GetProperty("acceptNumber").ValueKind);
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("report").GetProperty("rejectNumber").ValueKind);
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("report").GetProperty("result").ValueKind);

        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/inspections/{id}/report", new { lot = "LOT-1", sampleSize = 8, defectsFound = 1, result = "Rejected", lines = new[] { new { parameter = "Length", specification = "10 mm", actual = "11 mm", result = "Fail" } } })).StatusCode);
        detail = await Json(await c.GetAsync($"/api/inspections/{id}"));
        Assert.Equal(8, detail.GetProperty("report").GetProperty("sampleSize").GetInt32());
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("report").GetProperty("acceptNumber").ValueKind);
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("report").GetProperty("lotSize").ValueKind);
        Assert.Equal("Rejected", detail.GetProperty("report").GetProperty("result").GetString());
        Assert.Equal("Fail", detail.GetProperty("report").GetProperty("lines")[0].GetProperty("result").GetString());

        var ncr = await Json(await c.PostAsync($"/api/inspections/{id}/ncr", null));
        Assert.Matches(@"^NCR-\d{4}-\d{4}$", ncr.GetProperty("number").GetString());
        var record = await Json(await c.GetAsync($"/api/ncr/{ncr.GetProperty("id").GetGuid()}"));
        Assert.Equal("TEST-AQL", record.GetProperty("partNumber").GetString());
        Assert.Equal(40, record.GetProperty("quantityAffected").GetInt32());
        Assert.Equal("Sample\nLength, spec 10 mm, actual 11 mm, Fail\nAQL defects: found 1", record.GetProperty("found").GetString());
        Assert.Equal(JsonValueKind.Null, record.GetProperty("repairable").ValueKind);
    }

    [Fact]
    public async Task Ncr_decision_is_a_permission_and_the_number_stays_editable()
    {
        var admin = await app.SetupAdminAsync();
        await SeedLists();
        var part = await LineAndPart(admin, "Test Line", "TEST-NCR");
        var role = (await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test NCR Maker", permissions = new[] { "ncr.view", "ncr.create", "ncr.edit" } }))).GetProperty("id").GetGuid();
        await admin.PostAsJsonAsync("/api/users", new { displayName = "Test Maker", email = "ncr.maker@example.test", isActive = true, roleIds = new[] { role }, mustChangePassword = false, password = "test-password-2" });
        var maker = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await maker.PostAsJsonAsync("/api/auth/login", new { email = "ncr.maker@example.test", password = "test-password-2" })).StatusCode);

        var made = await Json(await maker.PostAsJsonAsync("/api/ncr", new { partId = part, quantityAffected = 3, found = "Test crack", foundByName = "Test Maker", number = "NCR-2026-0042" }));
        var id = made.GetProperty("id").GetGuid();
        Assert.Equal("NCR-2026-0042", made.GetProperty("number").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await maker.PostAsJsonAsync($"/api/ncr/{id}/decision", new { repairable = "Yes" })).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/ncr/{id}/decision", new { repairable = "No", disposition = "Scrap", reason = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/ncr/{id}/decision", new { repairable = "No", disposition = "Scrap", reason = "Test cannot be used" })).StatusCode);
        var d = await Json(await admin.GetAsync($"/api/ncr/{id}"));
        Assert.Equal("No", d.GetProperty("repairable").GetString());
        Assert.Equal("Scrap", d.GetProperty("disposition").GetString());
        Assert.Equal("Test Admin", d.GetProperty("decidedByName").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/ncr/{id}/repair", new { typeId = Guid.NewGuid() })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await maker.PutAsJsonAsync($"/api/ncr/{id}", new { partId = part, quantityAffected = 3, found = "Test crack", foundByName = "Test Maker", number = "NCR-2026-0043" })).StatusCode);
        Assert.Equal("NCR-2026-0043", (await Json(await admin.GetAsync($"/api/ncr/{id}"))).GetProperty("number").GetString());
    }

    [Fact]
    public async Task A_yes_decision_can_create_a_repair_order_without_changing_other_repairs()
    {
        var c = await app.SetupAdminAsync();
        await SeedLists();
        var part = await LineAndPart(c, "Test Line", "TEST-REP");
        var type = (await Json(await c.PostAsJsonAsync("/api/wo-types", new { name = "Test Repair", prefix = "TR", kind = "repair", color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();
        var existing = (await Json(await c.PostAsJsonAsync("/api/wo", new { typeId = type, title = "Test existing repair", partId = part, signOffRequired = false }))).GetProperty("id").GetGuid();

        var ncr = (await Json(await c.PostAsJsonAsync("/api/ncr", new { partId = part, found = "Test", number = "NCR-2026-0007" }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/ncr/{ncr}/decision", new { repairable = "Yes" })).StatusCode);
        var wo = await Json(await c.PostAsJsonAsync($"/api/ncr/{ncr}/repair", new { typeId = type }));
        Assert.NotEqual(existing, wo.GetProperty("id").GetGuid());
        var old = await Json(await c.GetAsync($"/api/wo/{existing}"));
        Assert.Equal("Test existing repair", old.GetProperty("title").GetString());
        Assert.Equal("New", old.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Repair_profile_uses_an_existing_drawing_link_and_does_not_rewrite_the_order()
    {
        var c = await app.SetupAdminAsync();
        var part = await LineAndPart(c, "Test Line", "TEST-PROF");
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync($"/api/repair/profiles/{part}", new { drawingId = Guid.NewGuid(), parts = Array.Empty<object>() })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/repair/profiles/{part}", new { workInstructionId = (Guid?)null, drawingId = (Guid?)null, parts = new[] { new { partNumber = "TEST-BOLT", description = "Bolt", quantity = 2, notes = (string?)null } } })).StatusCode);
        var profile = await Json(await c.GetAsync($"/api/repair/profiles/{part}"));
        Assert.Equal("TEST-BOLT", profile.GetProperty("profile").GetProperty("parts")[0].GetProperty("partNumber").GetString());
        Assert.Equal(JsonValueKind.Null, profile.GetProperty("profile").GetProperty("drawingId").ValueKind);
    }

    [Fact]
    public async Task Development_packet_stays_out_of_the_part_master_until_an_explicit_release()
    {
        var c = await app.SetupAdminAsync();
        var line = (await Json(await c.PostAsJsonAsync("/api/eng/lines", new { name = "Test Dev Line", isHidden = false }))).GetProperty("id").GetGuid();
        var viewer = app.Client();
        var role = (await Json(await c.PostAsJsonAsync("/api/roles", new { name = "Test Nobody", permissions = new[] { "wo.view" } }))).GetProperty("id").GetGuid();
        await c.PostAsJsonAsync("/api/users", new { displayName = "Test Viewer", email = "dev.viewer@example.test", isActive = true, roleIds = new[] { role }, mustChangePassword = false, password = "test-password-2" });
        Assert.Equal(HttpStatusCode.OK, (await viewer.PostAsJsonAsync("/api/auth/login", new { email = "dev.viewer@example.test", password = "test-password-2" })).StatusCode);
        var made = await Json(await viewer.PostAsJsonAsync("/api/development", new { partNumber = "TEST-DEV-1", description = "Test packet", productLineId = line }));
        var id = made.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await viewer.PostAsJsonAsync($"/api/development/{id}/notes", new { text = "Test note" })).StatusCode);
        var packet = await Json(await viewer.GetAsync($"/api/development/{id}"));
        Assert.Equal("Open", packet.GetProperty("status").GetString());
        Assert.Equal("Test Viewer", packet.GetProperty("notes")[0].GetProperty("authorName").GetString());
        Assert.Equal(JsonValueKind.Null, packet.GetProperty("releaseChoice").ValueKind);

        var before = await Json(await c.GetAsync($"/api/eng/parts?lineId={line}"));
        Assert.Empty(before.GetProperty("rows").EnumerateArray());

        var released = await Json(await viewer.PostAsJsonAsync($"/api/development/{id}/release", new { choice = "sell", addPart = true, addDrawings = false }));
        Assert.Equal("Released to sell", released.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, released.GetProperty("partId").ValueKind);
        var again = await Json(await viewer.PostAsJsonAsync($"/api/development/{id}/release", new { choice = "sell", addPart = true, addDrawings = false }));
        Assert.Equal(released.GetProperty("partId").GetGuid(), again.GetProperty("partId").GetGuid());
        Assert.Contains("already", again.GetProperty("partNote").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await viewer.PostAsJsonAsync($"/api/development/{id}/release", new { choice = "production", addPart = false, addDrawings = false })).StatusCode);
    }

    [Fact]
    public async Task Fai_fail_still_waits_for_review_and_the_new_permissions_are_grantable()
    {
        var admin = await app.SetupAdminAsync();
        var type = (await Json(await admin.PostAsJsonAsync("/api/wo-types", new { name = "Test FAI", prefix = "TF", kind = "fai", color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();
        var id = (await Json(await admin.PostAsJsonAsync("/api/wo", new { typeId = type, title = "Test FAI fail", signOffRequired = false }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/wo/{id}/close", new { reason = "Test out of tolerance", faiResult = "Fail" })).StatusCode);
        var d = await Json(await admin.GetAsync($"/api/wo/{id}"));
        Assert.Equal("FAI review", d.GetProperty("status").GetString());
        Assert.Equal("Pending review", d.GetProperty("faiDisposition").GetString());
        var perms = await Json(await admin.GetAsync("/api/permissions"));
        Assert.Contains(perms.EnumerateArray(), p => p.GetProperty("key").GetString() == "ncr.decide");
    }

    [Fact]
    public async Task The_Administrator_role_gains_NCR_and_no_other_role_does()
    {
        var c = await app.SetupAdminAsync();
        var admin = (await Json(await c.PostAsJsonAsync("/api/roles", new { name = "Administrator", permissions = new[] { "wo.view" } }))).GetProperty("id").GetGuid();
        var other = (await Json(await c.PostAsJsonAsync("/api/roles", new { name = "Test Techs", permissions = new[] { "wo.view", "roles.manage" } }))).GetProperty("id").GetGuid();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TorqdDb>();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261209000450_ModuleBuild");
        await migrator.MigrateAsync();
        var ncr = new[] { "ncr.view", "ncr.create", "ncr.edit", "ncr.decide", "ncr.delete" };
        foreach (var p in ncr)
        {
            Assert.True(await db.RolePermissions.AnyAsync(x => x.RoleId == admin && x.Permission == p));
            Assert.False(await db.RolePermissions.AnyAsync(x => x.RoleId == other && x.Permission == p));
        }
        Assert.True(await db.RolePermissions.AnyAsync(x => x.RoleId == admin && x.Permission == "inspections.delete"));
        Assert.False(await db.RolePermissions.AnyAsync(x => x.RoleId == other && x.Permission == "inspections.delete"));
    }
}
