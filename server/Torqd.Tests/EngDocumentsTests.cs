using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Torqd.Api.Data;
using Torqd.Api.Files;

namespace Torqd.Tests;

[Collection("db")]
public class EngDocumentsTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    static byte[] Text(string s) => Encoding.UTF8.GetBytes(s);

    static MultipartFormDataContent VersionFile(string text, string name = "update.pdf")
    {
        var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(Text(text)), "file", name);
        return form;
    }

    static async Task<Guid> Folder(HttpClient c, Guid? parent, string name)
    {
        var r = await c.PostAsJsonAsync("/api/files/folders", new { parentId = parent, name });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    static async Task<Guid> Upload(HttpClient c, Guid folderId, string name, string text = "test")
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(folderId.ToString()), "folderId" },
            { new StringContent("new"), "mode" },
            { new ByteArrayContent(Text(text)), "files", name },
            { new StringContent(name), "paths" },
        };
        var r = await c.PostAsync("/api/files/upload", form);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await Json(r)).GetProperty("results")[0].GetProperty("fileId").GetGuid();
    }

    static async Task<(Guid iso, Guid procedures, Guid manual)> Tree(HttpClient c)
    {
        var iso = await Folder(c, null, "ISO Compliance documents");
        var p02 = await Folder(c, iso, "02_Procedures");
        var procedures = await Folder(c, p02, "Procedures");
        var manual = await Folder(c, iso, "01_Quality_Manual");
        return (iso, procedures, manual);
    }

    [Fact]
    public async Task Procedures_lists_the_files_in_the_configured_folder_found_by_its_File_Room_path()
    {
        var c = await app.SetupAdminAsync();
        var (_, procedures, manual) = await Tree(c);
        await Upload(c, procedures, "PRO-GEN-001 - Control of Documents - Rev B.pdf");
        await Upload(c, procedures, "PRO-GEN-002 - Control of Records - Rev B.pdf");
        await Upload(c, manual, "LST-EQP-001 - Master Equipment List - Rev B.xlsx");
        await Upload(c, manual, "LST-GEN-001 - Master Document List - Rev B.xlsx");
        await Upload(c, manual, "LST-GEN-003 - Scope of Laboratory Activities - Rev A.xlsx");

        var list = await Json(await c.GetAsync("/api/eng/docs/procedures"));
        Assert.Equal("ISO Compliance documents / 02_Procedures / Procedures", list.GetProperty("path").GetString());
        var names = list.GetProperty("files").EnumerateArray().Select(x => x.GetProperty("file").GetProperty("name").GetString()!).Order().ToArray();
        Assert.Equal(["PRO-GEN-001 - Control of Documents - Rev B.pdf", "PRO-GEN-002 - Control of Records - Rev B.pdf"], names);
        Assert.False(list.GetProperty("files")[0].TryGetProperty("approval", out _));

        var cal = await Json(await c.GetAsync("/api/eng/docs/calibration"));
        Assert.Equal("LST-EQP-001 - Master Equipment List - Rev B.xlsx", cal.GetProperty("file").GetProperty("name").GetString());
        var docs = await Json(await c.GetAsync("/api/eng/docs/master-documents"));
        Assert.Equal("LST-GEN-001 - Master Document List - Rev B.xlsx", docs.GetProperty("file").GetProperty("name").GetString());
    }

    [Fact]
    public async Task Admin_can_repoint_the_tabs_and_approval_starts_off_with_nothing_shown()
    {
        var c = await app.SetupAdminAsync();
        var flags = await Json(await c.GetAsync("/api/config"));
        var areas = flags.GetProperty("approvalAreas").EnumerateArray().ToDictionary(a => a.GetProperty("key").GetString()!, a => a);
        Assert.False(areas["policies-procedures"].GetProperty("required").GetBoolean());
        Assert.False(areas["drawings"].GetProperty("required").GetBoolean());
        Assert.False(areas["work-instructions"].GetProperty("required").GetBoolean());
        Assert.Equal(3, areas.Count);

        var other = await Folder(c, null, "Other procedures");
        var f = await Upload(c, other, "Other.pdf");
        var put = await c.PutAsJsonAsync("/api/admin/document-settings/pointers", new { proceduresFolderId = other, calibrationFileId = f, masterDocumentsFileId = f });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var list = await Json(await c.GetAsync("/api/eng/docs/procedures"));
        Assert.Equal("Other procedures", list.GetProperty("path").GetString());
        Assert.Equal("Other.pdf", list.GetProperty("files")[0].GetProperty("file").GetProperty("name").GetString());

        var settings = await Json(await c.GetAsync("/api/admin/document-settings"));
        foreach (var a in settings.GetProperty("approval").EnumerateArray())
            Assert.False(a.GetProperty("required").GetBoolean());
    }

    [Fact]
    public async Task When_approval_is_off_a_saved_version_is_not_pending_and_turning_it_on_records_the_next_save()
    {
        var c = await app.SetupAdminAsync();
        var (_, procedures, _) = await Tree(c);
        var id = await Upload(c, procedures, "PRO-GEN-001 - Control of Documents - Rev B.pdf", "v1");
        var v2 = VersionFile("v2");
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/files/{id}/versions", v2)).StatusCode);
        var off = await Json(await c.GetAsync($"/api/eng/docs/approval/file/{id}"));
        Assert.False(off.GetProperty("required").GetBoolean());
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TorqdDb>();
            Assert.Equal(0, await db.DocumentEditApprovals.CountAsync());
        }

        var on = await c.PutAsJsonAsync("/api/admin/document-settings/approval", new { areas = new Dictionary<string, bool> { ["policies-procedures"] = true } });
        Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        var still = await Json(await c.GetAsync($"/api/eng/docs/approval/file/{id}"));
        Assert.True(still.GetProperty("required").GetBoolean());
        Assert.Equal(JsonValueKind.Null, still.GetProperty("status").ValueKind);

        var v3 = VersionFile("v3");
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/files/{id}/versions", v3)).StatusCode);
        var file = await Json(await c.GetAsync($"/api/files/{id}"));
        Assert.Equal(3, file.GetProperty("file").GetProperty("version").GetInt32());
        Assert.Equal("PRO-GEN-001 - Control of Documents - Rev B.pdf", file.GetProperty("file").GetProperty("name").GetString());

        var pending = await Json(await c.GetAsync($"/api/eng/docs/approval/file/{id}"));
        Assert.Equal("pending", pending.GetProperty("status").GetString());

        var catalog = await Json(await c.GetAsync("/api/permissions"));
        Assert.Contains(catalog.EnumerateArray(), p => p.GetProperty("key").GetString() == "docs.approve");

        var approved = await Json(await c.PostAsJsonAsync($"/api/eng/docs/approval/file/{id}/approve", new { }));
        Assert.Equal("approved", approved.GetProperty("status").GetString());
        Assert.Equal("Test Admin", approved.GetProperty("approvedByName").GetString());
    }

    [Fact]
    public async Task Approve_saved_edits_is_granted_on_a_role_and_is_forbidden_without_it()
    {
        var admin = await app.SetupAdminAsync();
        var (_, procedures, _) = await Tree(admin);
        var id = await Upload(admin, procedures, "PRO-GEN-001.pdf");
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/api/admin/document-settings/approval", new { areas = new Dictionary<string, bool> { ["policies-procedures"] = true } })).StatusCode);
        var v2 = VersionFile("v2");
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/files/{id}/versions", v2)).StatusCode);

        var role = await admin.PostAsJsonAsync("/api/roles", new { name = "Test Editor", permissions = new[] { "engineering.view", "files.view", "files.upload" } });
        Assert.Equal(HttpStatusCode.Created, role.StatusCode);
        var roleId = (await Json(role)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/users", new { displayName = "Test Editor", email = "test.editor@example.test", isActive = true, roleIds = new[] { roleId }, mustChangePassword = false, password = "test-password-2" })).StatusCode);

        var editor = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await editor.PostAsJsonAsync("/api/auth/login", new { email = "test.editor@example.test", password = "test-password-2" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.PostAsJsonAsync($"/api/eng/docs/approval/file/{id}/approve", new { })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/roles/{roleId}", new { name = "Test Editor", permissions = new[] { "engineering.view", "files.view", "files.upload", "docs.approve" } })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await editor.PostAsJsonAsync($"/api/eng/docs/approval/file/{id}/approve", new { })).StatusCode);
    }

    [Fact]
    public async Task A_master_file_is_edited_in_place_with_no_check_out_and_saving_never_changes_its_version()
    {
        const string secret = "test-secret-not-real-0123456789";
        using var configured = app.WithWebHostBuilder(b =>
        {
            b.UseSetting("DocumentServer:Url", "https://docs.example.test");
            b.UseSetting("DocumentServer:JwtSecret", secret);
            b.UseSetting("DocumentServer:AppUrl", "https://app.example.test");
        });
        var c = configured.CreateClient();
        c.DefaultRequestHeaders.Add("X-Torqd", "1");
        await c.PostAsJsonAsync("/api/setup", new { displayName = "Test Admin", email = "test.admin@example.test", password = "test-password-1", roleName = "Test Admin Role" });
        var (_, _, manual) = await Tree(c);
        var master = await Upload(c, manual, "LST-GEN-001 - Master Document List - Rev B.xlsx", "master-v1");
        var other = await Upload(c, manual, "Some Other List.xlsx", "other-v1");
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/eng/docs/master-documents")).StatusCode);

        // Even with a check-out left on it, a master file opens for editing, saves in place and keeps its key format.
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/files/{master}/checkout", null)).StatusCode);
        var ed = await Json(await c.GetAsync($"/api/files/{master}/editor"));
        Assert.True(ed.GetProperty("savesInPlace").GetBoolean());
        Assert.Equal("edit", ed.GetProperty("config").GetProperty("editorConfig").GetProperty("mode").GetString());
        Assert.EndsWith("-0", ed.GetProperty("config").GetProperty("document").GetProperty("key").GetString());
        var plain = await Json(await c.GetAsync($"/api/files/{other}/editor"));
        Assert.False(plain.GetProperty("savesInPlace").GetBoolean());
        Assert.True((await Json(await c.GetAsync($"/api/files/{master}"))).GetProperty("file").GetProperty("isMasterFile").GetBoolean());
        Assert.False((await Json(await c.GetAsync($"/api/files/{other}"))).GetProperty("file").GetProperty("isMasterFile").GetBoolean());

        using (var scope = configured.Services.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<FileService>();
            var db = scope.ServiceProvider.GetRequiredService<TorqdDb>();
            var file = await db.Files.FirstAsync(f => f.Id == master);
            var who = new Actor(null, "Test Editor");
            // a save while the editor stays open keeps the same editor key; the final save moves it on
            Assert.Equal("saved", (await svc.SaveInPlaceAsync(file, new MemoryStream(Text("master-edit-1")), who, endOfSession: false, default)).Outcome);
            Assert.Equal(0, file.EditorRev);
            Assert.Equal("saved", (await svc.SaveInPlaceAsync(file, new MemoryStream(Text("master-edit-2 longer")), who, endOfSession: true, default)).Outcome);
            Assert.Equal(1, file.EditorRev);
            Assert.Equal(1, file.CurrentVersion);
            Assert.Equal(1, await db.FileVersions.CountAsync(v => v.FileId == master));
        }

        var detail = await Json(await c.GetAsync($"/api/files/{master}"));
        Assert.Equal(1, detail.GetProperty("file").GetProperty("version").GetInt32());
        Assert.Equal("Test Editor", detail.GetProperty("file").GetProperty("updatedByName").GetString());
        Assert.Equal(1, detail.GetProperty("versions").GetArrayLength());
        Assert.Equal("master-edit-2 longer", await (await c.GetAsync($"/api/files/{master}/download")).Content.ReadAsStringAsync());
        var next = await Json(await c.GetAsync($"/api/files/{master}/editor"));
        Assert.EndsWith("-1", next.GetProperty("config").GetProperty("document").GetProperty("key").GetString());
    }

    [Fact]
    public async Task A_procedures_file_is_edited_in_place_with_no_check_out_and_saving_never_changes_its_version()
    {
        const string secret = "test-secret-not-real-0123456789";
        using var configured = app.WithWebHostBuilder(b =>
        {
            b.UseSetting("DocumentServer:Url", "https://docs.example.test");
            b.UseSetting("DocumentServer:JwtSecret", secret);
            b.UseSetting("DocumentServer:AppUrl", "https://app.example.test");
        });
        var c = configured.CreateClient();
        c.DefaultRequestHeaders.Add("X-Torqd", "1");
        await c.PostAsJsonAsync("/api/setup", new { displayName = "Test Admin", email = "test.admin@example.test", password = "test-password-1", roleName = "Test Admin Role" });
        var (_, procedures, _) = await Tree(c);
        var proc = await Upload(c, procedures, "PRO-GEN-001 - Control of Documents - Rev B.docx", "proc-v1");
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/files/{proc}/checkout", null)).StatusCode);
        var ed = await Json(await c.GetAsync($"/api/files/{proc}/editor"));
        Assert.True(ed.GetProperty("savesInPlace").GetBoolean());
        Assert.Equal("edit", ed.GetProperty("config").GetProperty("editorConfig").GetProperty("mode").GetString());
        Assert.EndsWith("-0", ed.GetProperty("config").GetProperty("document").GetProperty("key").GetString());
        Assert.False((await Json(await c.GetAsync($"/api/files/{proc}"))).GetProperty("file").GetProperty("isMasterFile").GetBoolean());

        using (var scope = configured.Services.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<FileService>();
            var db = scope.ServiceProvider.GetRequiredService<TorqdDb>();
            var file = await db.Files.FirstAsync(f => f.Id == proc);
            var who = new Actor(null, "Test Editor");
            Assert.Equal("saved", (await svc.SaveInPlaceAsync(file, new MemoryStream(Text("proc-edit")), who, endOfSession: true, default)).Outcome);
            Assert.Equal(1, file.EditorRev);
            Assert.Equal(1, file.CurrentVersion);
            Assert.Equal(1, await db.FileVersions.CountAsync(v => v.FileId == proc));
        }

        var detail = await Json(await c.GetAsync($"/api/files/{proc}"));
        Assert.Equal(1, detail.GetProperty("file").GetProperty("version").GetInt32());
        Assert.Equal("proc-edit", await (await c.GetAsync($"/api/files/{proc}/download")).Content.ReadAsStringAsync());
        Assert.EndsWith("-1", (await Json(await c.GetAsync($"/api/files/{proc}/editor"))).GetProperty("config").GetProperty("document").GetProperty("key").GetString());
    }

    [Fact]
    public async Task Other_editor_files_keep_versioning_and_share_one_session_until_the_last_person_closes()
    {
        const string secret = "test-secret-not-real-0123456789";
        using var configured = app.WithWebHostBuilder(b =>
        {
            b.UseSetting("DocumentServer:Url", "https://docs.example.test");
            b.UseSetting("DocumentServer:JwtSecret", secret);
            b.UseSetting("DocumentServer:AppUrl", "https://app.example.test");
        });
        var c = configured.CreateClient();
        c.DefaultRequestHeaders.Add("X-Torqd", "1");
        await c.PostAsJsonAsync("/api/setup", new { displayName = "Test Admin", email = "test.admin@example.test", password = "test-password-1", roleName = "Test Admin Role" });
        var (_, _, manual) = await Tree(c);
        var id = await Upload(c, manual, "Some Notes.docx", "notes-v1");
        var ed = await Json(await c.GetAsync($"/api/files/{id}/editor"));
        Assert.False(ed.GetProperty("savesInPlace").GetBoolean());
        var key0 = ed.GetProperty("config").GetProperty("document").GetProperty("key").GetString()!;
        Assert.EndsWith("-0", key0);

        using (var scope = configured.Services.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<FileService>();
            var db = scope.ServiceProvider.GetRequiredService<TorqdDb>();
            var file = await db.Files.FirstAsync(f => f.Id == id);
            var who = new Actor(null, "Test Editor");
            Assert.Equal("versioned", (await svc.AddVersionAsync(file, new MemoryStream(Text("notes-v2")), who, "Saved from the editor", default)).Outcome);
            Assert.Equal(2, file.CurrentVersion);
            Assert.Equal(0, file.EditorRev);
            var mid = await Json(await c.GetAsync($"/api/files/{id}/editor"));
            Assert.Equal(key0, mid.GetProperty("config").GetProperty("document").GetProperty("key").GetString());
            await svc.EndEditorSessionAsync(file, default);
            Assert.Equal(1, file.EditorRev);
        }

        var after = await Json(await c.GetAsync($"/api/files/{id}"));
        Assert.Equal(2, after.GetProperty("file").GetProperty("version").GetInt32());
        Assert.Equal(2, after.GetProperty("versions").GetArrayLength());
        Assert.EndsWith("-1", (await Json(await c.GetAsync($"/api/files/{id}/editor"))).GetProperty("config").GetProperty("document").GetProperty("key").GetString());
    }

    [Fact]
    public async Task Procedures_and_master_lists_show_the_folder_layout_of_the_same_File_Room_files()
    {
        var c = await app.SetupAdminAsync();
        var (_, procedures, manual) = await Tree(c);
        await Upload(c, procedures, "PRO-GEN-001 - Control of Documents - Rev B.pdf");
        var sub = await Folder(c, procedures, "Customer");
        var subFile = await Upload(c, sub, "PRO-GEN-009 - Extra.pdf");
        var list = await Json(await c.GetAsync("/api/eng/docs/procedures"));
        Assert.Equal("Customer", list.GetProperty("folders")[0].GetProperty("name").GetString());
        Assert.DoesNotContain(list.GetProperty("files").EnumerateArray(), f => f.GetProperty("file").GetProperty("name").GetString() == "PRO-GEN-009 - Extra.pdf");
        var inside = await Json(await c.GetAsync($"/api/eng/docs/procedures?folderId={sub}"));
        Assert.Equal(subFile, inside.GetProperty("files")[0].GetProperty("file").GetProperty("id").GetGuid());
        Assert.Equal("PRO-GEN-009 - Extra.pdf", inside.GetProperty("files")[0].GetProperty("file").GetProperty("name").GetString());

        var group = await Folder(c, manual, "Equipment");
        await Upload(c, group, "LST-EQP-009 - Extra List.xlsx");
        await Upload(c, group, "POL-GEN-009 - Not a list.pdf");
        var lists = await Json(await c.GetAsync("/api/eng/docs/master-lists"));
        Assert.Equal("Equipment", lists.GetProperty("folders")[0].GetProperty("name").GetString());
        var inGroup = await Json(await c.GetAsync($"/api/eng/docs/master-lists?folderId={group}"));
        Assert.Equal(1, inGroup.GetProperty("files").GetArrayLength());
        Assert.Equal("LST-EQP-009 - Extra List.xlsx", inGroup.GetProperty("files")[0].GetProperty("name").GetString());
        var opened = await Json(await c.GetAsync($"/api/eng/docs/master-documents?fileId={inGroup.GetProperty("files")[0].GetProperty("id").GetGuid()}"));
        Assert.Equal("LST-EQP-009 - Extra List.xlsx", opened.GetProperty("file").GetProperty("name").GetString());
    }
}
