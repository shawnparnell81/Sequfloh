using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Torqd.Api.Data;

namespace Torqd.Tests;

/// <summary>Import file / Import folder, the Admin Imports switch, the filled-form lock, plus-address emails and the version check.</summary>
[Collection("db")]
public class ImportsTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    static MultipartFormDataContent File(string name, string text = "test", params (string k, string v)[] extra)
    {
        var f = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes(text)), "file", name } };
        foreach (var (k, v) in extra) f.Add(new StringContent(v), k);
        return f;
    }

    async Task<HttpClient> UserWith(HttpClient admin, string email, params string[] perms)
    {
        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test " + email, permissions = perms }));
        (await admin.PostAsJsonAsync("/api/users", new { displayName = "Test " + email, email, isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" })).EnsureSuccessStatusCode();
        var c = app.Client();
        (await c.PostAsJsonAsync("/api/auth/login", new { email, password = "test-password-2" })).EnsureSuccessStatusCode();
        return c;
    }

    [Fact]
    public async Task Work_instructions_import_as_drafts_named_by_file_and_never_overwrite()
    {
        var c = await app.SetupAdminAsync();
        var r = await c.PostAsync("/api/eng/wi/import", File("WI-TEST-001 Test Assembly.pdf"));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var list = await Json(await c.GetAsync("/api/eng/wi?status=&q="));
        var wi = Assert.Single(list.EnumerateArray());
        Assert.Equal("WI-TEST-001 Test Assembly", wi.GetProperty("number").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsync("/api/eng/wi/import", File("WI-TEST-001 Test Assembly.docx"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync("/api/eng/wi/import", File("WI-TEST-002.exe"))).StatusCode);
        Assert.Single((await Json(await c.GetAsync("/api/eng/wi?status=&q="))).EnumerateArray());
    }

    [Fact]
    public async Task Procedures_import_into_the_chosen_folder_and_skip_same_names()
    {
        var c = await app.SetupAdminAsync();
        Guid? parent = null;
        foreach (var n in new[] { "ISO Compliance documents", "02_Procedures", "Procedures" })
            parent = (await Json(await c.PostAsJsonAsync("/api/files/folders", new { parentId = parent, name = n }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync("/api/eng/docs/procedures/import", File("PRO-TEST-001 - Test Procedure.pdf"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsync("/api/eng/docs/procedures/import", File("PRO-TEST-001 - Test Procedure.pdf", "other"))).StatusCode);
        var list = await Json(await c.GetAsync("/api/eng/docs/procedures"));
        var only = Assert.Single(list.GetProperty("files").EnumerateArray());
        Assert.Equal("PRO-TEST-001 - Test Procedure.pdf", only.GetProperty("file").GetProperty("name").GetString());
        Assert.Equal(1, only.GetProperty("file").GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task Filled_forms_import_into_a_section_keep_folders_and_are_locked_to_Edit_filled_forms()
    {
        var c = await app.SetupAdminAsync();
        var folder = "06_Test_Data_Projects / Validation Documents / Test Lot";
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync("/api/forms/filled/import", File("VAL-TEST-1 - Test FPI.xlsx", "x", ("kind", "validation"), ("folder", folder)))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsync("/api/forms/filled/import", File("VAL-TEST-1 - Test FPI.xlsx", "x", ("kind", "validation"), ("folder", folder)))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync("/api/forms/filled/import", File("x.jpg", "x", ("kind", "validation")))).StatusCode);
        var rows = await Json(await c.GetAsync("/api/forms/filled?kind=validation"));
        var row = Assert.Single(rows.EnumerateArray());
        Assert.Equal("VAL-TEST-1 - Test FPI.xlsx", row.GetProperty("fileName").GetString());
        Assert.Equal(folder, row.GetProperty("reference").GetString());
        var id = row.GetProperty("id").GetGuid();

        // Fill-only people can view and print, not edit or replace.
        var filler = await UserWith(c, "filler@example.test", "forms.view", "forms.fill");
        Assert.Equal(HttpStatusCode.OK, (await filler.GetAsync($"/api/forms/filled/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await filler.PostAsync($"/api/forms/filled/{id}/version", File("VAL-TEST-1 - Test FPI.xlsx", "changed"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await filler.PutAsJsonAsync($"/api/forms/filled/{id}", new { reference = "Changed" })).StatusCode);

        var editor = await UserWith(c, "editor@example.test", "forms.view", "forms.filled.edit");
        // An imported Validation form is completed, so it is locked even for people who may edit filled forms.
        Assert.Equal(HttpStatusCode.Conflict, (await editor.PutAsJsonAsync($"/api/forms/filled/{id}", new { reference = folder })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await editor.PostAsync($"/api/forms/filled/{id}/version", File("VAL-TEST-1 - Test FPI.xlsx", "changed"))).StatusCode);
        Assert.Contains((await Json(await c.GetAsync("/api/permissions"))).EnumerateArray(), p => p.GetProperty("key").GetString() == "forms.filled.edit");
    }

    [Fact]
    public async Task Inspection_requests_take_attached_files()
    {
        var c = await app.SetupAdminAsync();
        var line = (await Json(await c.PostAsJsonAsync("/api/eng/lines", new { name = "Test Line", isHidden = false }))).GetProperty("id").GetGuid();
        var part = (await Json(await c.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = "TEST-1", description = "Test", drawingNumber = (string?)null, customer = (string?)null, notes = (string?)null }))).GetProperty("id").GetGuid();
        var ir = (await Json(await c.PostAsJsonAsync("/api/inspections", new { partId = part, quantity = 1, reason = "Test", priority = "Low", include8D = false }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/inspections/{ir}/files", File("test photo.png"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsync($"/api/inspections/{ir}/files", File("test photo.png"))).StatusCode);
        var files = await Json(await c.GetAsync($"/api/inspections/{ir}/files"));
        var f = Assert.Single(files.EnumerateArray());
        Assert.Equal("test photo.png", f.GetProperty("name").GetString());
        Assert.Equal("test", await (await c.GetAsync($"/api/inspections/{ir}/files/{f.GetProperty("id").GetGuid()}")).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Imports_switch_is_on_by_default_and_off_blocks_every_import()
    {
        var c = await app.SetupAdminAsync();
        Assert.True((await Json(await c.GetAsync("/api/admin/imports"))).GetProperty("enabled").GetBoolean());
        Assert.True((await Json(await c.GetAsync("/api/config"))).GetProperty("importsEnabled").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync("/api/admin/imports", new { enabled = false })).StatusCode);
        Assert.False((await Json(await c.GetAsync("/api/config"))).GetProperty("importsEnabled").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsync("/api/eng/wi/import", File("WI-TEST-9.pdf"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsync("/api/eng/docs/procedures/import", File("PRO-TEST-9.pdf"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsync("/api/forms/filled/import", File("x.xlsx", "x", ("kind", "validation")))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsync("/api/eng/drawings/import", new MultipartFormDataContent())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsync("/api/fai/parts/import", new MultipartFormDataContent())).StatusCode);
        Assert.Empty((await Json(await c.GetAsync("/api/eng/wi?status=&q="))).EnumerateArray());
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync("/api/admin/imports", new { enabled = true })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync("/api/eng/wi/import", File("WI-TEST-9.pdf"))).StatusCode);
    }

    [Fact]
    public async Task Migration_gives_Edit_filled_forms_to_roles_that_manage_roles_and_creates_no_roles()
    {
        var c = await app.SetupAdminAsync();
        var admin = await Json(await c.PostAsJsonAsync("/api/roles", new { name = "Test Admins", permissions = new[] { "roles.manage" } }));
        var other = await Json(await c.PostAsJsonAsync("/api/roles", new { name = "Test Techs", permissions = new[] { "forms.fill" } }));
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TorqdDb>();
        var before = await db.Roles.CountAsync();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261203122814_WorkOrderLineNumberCodes");
        await migrator.MigrateAsync();
        Assert.Equal(before, await db.Roles.CountAsync());
        var adminId = admin.GetProperty("id").GetGuid(); var otherId = other.GetProperty("id").GetGuid();
        Assert.True(await db.RolePermissions.AnyAsync(p => p.RoleId == adminId && p.Permission == "forms.filled.edit"));
        Assert.False(await db.RolePermissions.AnyAsync(p => p.RoleId == otherId && p.Permission == "forms.filled.edit"));
    }

    [Fact]
    public async Task Plus_address_emails_are_accepted_and_stay_unique_ignoring_case()
    {
        var c = await app.SetupAdminAsync();
        var role = (await Json(await c.PostAsJsonAsync("/api/roles", new { name = "Test Role", permissions = new[] { "forms.view" } }))).GetProperty("id").GetGuid();
        var r = await c.PostAsJsonAsync("/api/users", new { displayName = "Test Plus", email = "Test.User+Admin@Example.test", isActive = true, roleIds = new[] { role }, mustChangePassword = false, password = "test-password-2" });
        Assert.True(r.IsSuccessStatusCode);
        Assert.Contains((await Json(await c.GetAsync("/api/users"))).EnumerateArray(), u => u.GetProperty("email").GetString() == "test.user+admin@example.test");
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync("/api/users", new { displayName = "Test Plus 2", email = "test.user+ADMIN@example.test", isActive = true, roleIds = new[] { role }, mustChangePassword = false, password = "test-password-2" })).StatusCode);
        var login = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await login.PostAsJsonAsync("/api/auth/login", new { email = "TEST.USER+admin@example.test", password = "test-password-2" })).StatusCode);
    }

    [Fact]
    public async Task Version_endpoint_answers_without_sign_in_and_is_not_cached()
    {
        var r = await app.Client().GetAsync("/api/version");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.False(string.IsNullOrEmpty((await Json(r)).GetProperty("version").GetString()));
        Assert.Contains("no-store", r.Headers.CacheControl?.ToString() ?? "");
    }
}
