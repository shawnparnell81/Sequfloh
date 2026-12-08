using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.AspNetCore.Hosting;
using Torqd.Api.Files;

namespace Torqd.Tests;

[Collection("db")]
public class FilesTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private static MultipartFormDataContent Form(Guid? folderId, string mode, params (string path, byte[] bytes)[] files)
    {
        var form = new MultipartFormDataContent();
        if (folderId is { } f) form.Add(new StringContent(f.ToString()), "folderId");
        form.Add(new StringContent(mode), "mode");
        foreach (var (path, bytes) in files)
        {
            form.Add(new ByteArrayContent(bytes), "files", Path.GetFileName(path));
            form.Add(new StringContent(path), "paths");
        }
        return form;
    }

    private static async Task<JsonElement> Upload(HttpClient c, Guid? folderId, string mode, params (string, byte[])[] files)
    {
        var r = await c.PostAsync("/api/files/upload", Form(folderId, mode, files));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await Json(r)).GetProperty("results");
    }

    private static byte[] Text(string s) => Encoding.UTF8.GetBytes(s);

    private static async Task<Guid> NewFolder(HttpClient c, Guid? parent, string name)
    {
        var r = await c.PostAsJsonAsync("/api/files/folders", new { parentId = parent, name });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task A_folder_sent_in_several_requests_lands_in_one_tree_and_sending_it_again_copies_nothing()
    {
        var c = await app.SetupAdminAsync();
        Assert.All((await Upload(c, null, "new", ("Test CSA Validation/Test Run 1/Test Data #1 (rev A).xlsx", Text("a")), ("Test CSA Validation/Test Notes.pdf", Text("b")))).EnumerateArray(),
            r => Assert.Equal("created", r.GetProperty("outcome").GetString()));
        Assert.All((await Upload(c, null, "new", ("Test CSA Validation/Test Run 1/Test Data #2.xlsx", Text("c")), ("Test CSA Validation/Test Run 2/Test Photo.jpg", Text("d")))).EnumerateArray(),
            r => Assert.Equal("created", r.GetProperty("outcome").GetString()));
        var root = await Json(await c.GetAsync("/api/files/browse"));
        var top = root.GetProperty("folders").EnumerateArray().Single();
        Assert.Equal("Test CSA Validation", top.GetProperty("name").GetString());
        var inside = await Json(await c.GetAsync($"/api/files/browse?folderId={top.GetProperty("id").GetGuid()}"));
        Assert.Equal(["Test Run 1", "Test Run 2"], inside.GetProperty("folders").EnumerateArray().Select(f => f.GetProperty("name").GetString()!).Order().ToArray());
        var run1 = inside.GetProperty("folders").EnumerateArray().First(f => f.GetProperty("name").GetString() == "Test Run 1").GetProperty("id").GetGuid();
        Assert.Equal(["Test Data #1 (rev A).xlsx", "Test Data #2.xlsx"], (await Json(await c.GetAsync($"/api/files/browse?folderId={run1}"))).GetProperty("files").EnumerateArray().Select(f => f.GetProperty("name").GetString()!).Order().ToArray());

        var again = await Upload(c, null, "new", ("Test CSA Validation/Test Run 1/Test Data #1 (rev A).xlsx", Text("a")), ("Test CSA Validation/Test Run 2/Test Extra.txt", Text("e")));
        Assert.Equal("conflict", again[0].GetProperty("outcome").GetString());
        Assert.Equal("created", again[1].GetProperty("outcome").GetString());
        Assert.Equal(2, (await Json(await c.GetAsync($"/api/files/browse?folderId={run1}"))).GetProperty("files").GetArrayLength());

        // every depth is kept: ISO folder / project / validation / run / sub-run / file
        var deep = await Upload(c, null, "new", ("Test ISO Docs/Test Projects/Test CSA Validation/Test Run 3/Test Sub/Test Deep.xlsx", Text("f")));
        Assert.Equal("created", deep[0].GetProperty("outcome").GetString());
        Guid? at = null;
        foreach (var name in new[] { "Test ISO Docs", "Test Projects", "Test CSA Validation", "Test Run 3", "Test Sub" })
        {
            var b = await Json(await c.GetAsync(at is null ? "/api/files/browse" : $"/api/files/browse?folderId={at}"));
            at = b.GetProperty("folders").EnumerateArray().Single(f => f.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
        }
        Assert.Equal("Test Deep.xlsx", (await Json(await c.GetAsync($"/api/files/browse?folderId={at}"))).GetProperty("files")[0].GetProperty("name").GetString());

        // the whole top folder sent again, with different capitals, matches the folders already there: no second tree, existing files are "Name taken"
        var whole = await Upload(c, null, "new", ("TEST ISO DOCS/test projects/Test CSA Validation/Test Run 3/Test Sub/Test Deep.xlsx", Text("f")), ("TEST ISO DOCS/test projects/Test New Run/Test New.pdf", Text("g")));
        Assert.Equal("conflict", whole[0].GetProperty("outcome").GetString());
        Assert.Equal("created", whole[1].GetProperty("outcome").GetString());
        var tops = (await Json(await c.GetAsync("/api/files/browse"))).GetProperty("folders").EnumerateArray().Select(f => f.GetProperty("name").GetString()!).Order().ToArray();
        Assert.Equal(["Test CSA Validation", "Test ISO Docs"], tops);
    }

    [Fact]
    public async Task Uploads_keep_the_exact_name_and_a_same_name_upload_is_never_renamed()
    {
        var c = await app.SetupAdminAsync();
        var first = await Upload(c, null, "new", ("Test Report Rev A.xlsx", Text("one")));
        Assert.Equal("created", first[0].GetProperty("outcome").GetString());

        var dup = await Upload(c, null, "new", ("test report rev a.XLSX", Text("two")));
        Assert.Equal("conflict", dup[0].GetProperty("outcome").GetString());

        var browse = await Json(await c.GetAsync("/api/files/browse"));
        Assert.Equal(1, browse.GetProperty("files").GetArrayLength());
        Assert.Equal("Test Report Rev A.xlsx", browse.GetProperty("files")[0].GetProperty("name").GetString());

        var ver = await Upload(c, null, "version", ("Test Report Rev A.xlsx", Text("three")));
        Assert.Equal("versioned", ver[0].GetProperty("outcome").GetString());
        var id = ver[0].GetProperty("fileId").GetGuid();
        var file = await Json(await c.GetAsync($"/api/files/{id}"));
        Assert.Equal(2, file.GetProperty("file").GetProperty("version").GetInt32());
        Assert.Equal(2, file.GetProperty("versions").GetArrayLength());

        var latest = await c.GetAsync($"/api/files/{id}/download");
        Assert.Equal("three", await latest.Content.ReadAsStringAsync());
        Assert.Equal("Test Report Rev A.xlsx", latest.Content.Headers.ContentDisposition?.FileNameStar ?? latest.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.Equal("one", await (await c.GetAsync($"/api/files/{id}/download?v=1")).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Folder_uploads_rebuild_the_folders_and_bad_names_or_paths_are_refused()
    {
        var c = await app.SetupAdminAsync();
        var r = await Upload(c, null, "new",
            ("Test Line A/Inspections/Test Sheet.csv", Text("a,b\n1,2")),
            ("Test Line A/Test Notes.txt", Text("x")),
            ("../escape.txt", Text("x")),
            ("Test Line A/bad:name.txt", Text("x")));
        Assert.Equal(new[] { "created", "created", "invalid", "invalid" }, r.EnumerateArray().Select(x => x.GetProperty("outcome").GetString()));

        var root = await Json(await c.GetAsync("/api/files/browse"));
        Assert.Equal("Test Line A", root.GetProperty("folders")[0].GetProperty("name").GetString());
        var lineA = root.GetProperty("folders")[0].GetProperty("id").GetGuid();
        var inside = await Json(await c.GetAsync($"/api/files/browse?folderId={lineA}"));
        Assert.Equal("Inspections", inside.GetProperty("folders")[0].GetProperty("name").GetString());
        Assert.Equal("Test Notes.txt", inside.GetProperty("files")[0].GetProperty("name").GetString());

        var trailing = await c.PostAsJsonAsync("/api/files/folders", new { parentId = (Guid?)null, name = "Trailing " });
        Assert.Equal(HttpStatusCode.BadRequest, trailing.StatusCode);
    }

    [Fact]
    public async Task Rename_and_move_check_names_and_a_folder_cannot_go_inside_itself()
    {
        var c = await app.SetupAdminAsync();
        var a = await NewFolder(c, null, "Test A");
        var b = await NewFolder(c, a, "Test B");
        var up = await Upload(c, null, "new", ("Test One.pdf", Text("%PDF-1.4")), ("Test Two.pdf", Text("%PDF-1.4")));
        var one = up[0].GetProperty("fileId").GetGuid();

        Assert.Equal(HttpStatusCode.Conflict, (await c.PutAsJsonAsync($"/api/files/{one}", new { name = "Test Two.pdf", folderId = (Guid?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/files/{one}", new { name = "Test One Renamed.pdf", folderId = b })).StatusCode);
        var inB = await Json(await c.GetAsync($"/api/files/browse?folderId={b}"));
        Assert.Equal("Test One Renamed.pdf", inB.GetProperty("files")[0].GetProperty("name").GetString());

        Assert.Equal(HttpStatusCode.Conflict, (await c.PutAsJsonAsync($"/api/files/folders/{a}", new { name = "Test A", parentId = b })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync("/api/files/folders", new { parentId = (Guid?)null, name = "test a" })).StatusCode);
    }

    [Fact]
    public async Task Check_out_locks_the_file_for_everyone_else_until_check_in()
    {
        var admin = await app.SetupAdminAsync();
        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test Files", permissions = new[] { "files.view", "files.upload", "files.edit", "files.delete" } }));
        await admin.PostAsJsonAsync("/api/users", new { displayName = "Test Other", email = "test.other@example.test", isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" });
        var other = app.Client();
        await other.PostAsJsonAsync("/api/auth/login", new { email = "test.other@example.test", password = "test-password-2" });

        var id = (await Upload(admin, null, "new", ("Test Locked.docx", Text("v1"))))[0].GetProperty("fileId").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/files/{id}/checkout", null)).StatusCode);

        var v = new MultipartFormDataContent { { new ByteArrayContent(Text("v2")), "file", "Test Locked.docx" } };
        Assert.Equal(HttpStatusCode.Conflict, (await other.PostAsync($"/api/files/{id}/versions", v)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await other.PutAsJsonAsync($"/api/files/{id}", new { name = "X.docx", folderId = (Guid?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await other.DeleteAsync($"/api/files/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsync($"/api/files/{id}/undo-checkout", null)).StatusCode);

        var checkin = new MultipartFormDataContent { { new ByteArrayContent(Text("v2")), "file", "anything.docx" }, { new StringContent("Test note"), "note" } };
        var r = await admin.PostAsync($"/api/files/{id}/checkin", checkin);
        Assert.Equal(2, (await Json(r)).GetProperty("version").GetInt32());
        var f = await Json(await other.GetAsync($"/api/files/{id}"));
        Assert.Equal("Test Locked.docx", f.GetProperty("file").GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, f.GetProperty("file").GetProperty("checkedOutById").ValueKind);
    }

    [Fact]
    public async Task Folders_export_as_a_zip_and_import_back_with_the_same_names()
    {
        var c = await app.SetupAdminAsync();
        await Upload(c, null, "new", ("Test Export/Sub Folder/Test Data.csv", Text("a,b")), ("Test Export/Test Top.txt", Text("top")));
        await NewFolder(c, (await Json(await c.GetAsync("/api/files/browse"))).GetProperty("folders")[0].GetProperty("id").GetGuid(), "Test Empty");
        var exportId = (await Json(await c.GetAsync("/api/files/browse"))).GetProperty("folders")[0].GetProperty("id").GetGuid();

        var zipBytes = await (await c.GetAsync($"/api/files/export?folderId={exportId}")).Content.ReadAsByteArrayAsync();
        using (var zip = new ZipArchive(new MemoryStream(zipBytes)))
        {
            var names = zip.Entries.Select(e => e.FullName).ToHashSet();
            Assert.Contains("Test Top.txt", names);
            Assert.Contains("Sub Folder/Test Data.csv", names);
            Assert.Contains("Test Empty/", names);
        }

        var target = await NewFolder(c, null, "Test Import Target");
        var form = new MultipartFormDataContent { { new ByteArrayContent(zipBytes), "file", "x.zip" }, { new StringContent(target.ToString()), "folderId" } };
        var first = await Json(await c.PostAsync("/api/files/import", form));
        Assert.All(first.GetProperty("results").EnumerateArray(), x => Assert.Equal("created", x.GetProperty("outcome").GetString()));
        var inside = await Json(await c.GetAsync($"/api/files/browse?folderId={target}"));
        Assert.Equal(new[] { "Sub Folder", "Test Empty" }, inside.GetProperty("folders").EnumerateArray().Select(x => x.GetProperty("name").GetString()));

        var again = new MultipartFormDataContent { { new ByteArrayContent(zipBytes), "file", "x.zip" }, { new StringContent(target.ToString()), "folderId" } };
        var second = await Json(await c.PostAsync("/api/files/import", again));
        Assert.All(second.GetProperty("results").EnumerateArray(), x => Assert.Equal("conflict", x.GetProperty("outcome").GetString()));
    }

    [Fact]
    public async Task Excel_Word_and_CSV_files_preview_their_contents()
    {
        var c = await app.SetupAdminAsync();
        byte[] xlsx;
        using (var wb = new XLWorkbook())
        {
            var ws = wb.AddWorksheet("Test Sheet");
            ws.Cell(1, 1).Value = "Qty";
            ws.Cell(2, 1).Value = 4;
            ws.Cell(3, 1).Value = 6;
            ws.Cell(4, 1).FormulaA1 = "SUM(A2:A3)";
            var ms = new MemoryStream();
            wb.SaveAs(ms);
            xlsx = ms.ToArray();
        }
        byte[] docx;
        using (var ms = new MemoryStream())
        {
            using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document))
            {
                var main = doc.AddMainDocumentPart();
                main.Document = new Document(new Body(new Paragraph(new Run(new Text("Test paragraph one")))));
            }
            docx = ms.ToArray();
        }
        var r = await Upload(c, null, "new", ("Test Book.xlsx", xlsx), ("Test Doc.docx", docx), ("Test Quoted.csv", Text("name,note\n\"Test, Inc\",\"say \"\"hi\"\"\"")));

        var x = await Json(await c.GetAsync($"/api/files/{r[0].GetProperty("fileId").GetGuid()}/preview"));
        Assert.Equal("Test Sheet", x.GetProperty("sheets")[0].GetProperty("name").GetString());
        Assert.Equal("10", x.GetProperty("sheets")[0].GetProperty("rows")[3][0].GetString());

        var d = await Json(await c.GetAsync($"/api/files/{r[1].GetProperty("fileId").GetGuid()}/preview"));
        Assert.Equal("Test paragraph one", d.GetProperty("paragraphs")[0].GetString());

        var csv = await Json(await c.GetAsync($"/api/files/{r[2].GetProperty("fileId").GetGuid()}/preview"));
        Assert.Equal("Test, Inc", csv.GetProperty("sheets")[0].GetProperty("rows")[1][0].GetString());
        Assert.Equal("say \"hi\"", csv.GetProperty("sheets")[0].GetProperty("rows")[1][1].GetString());
    }

    [Fact]
    public async Task File_permissions_come_from_roles_and_search_finds_files()
    {
        var admin = await app.SetupAdminAsync();
        await Upload(admin, null, "new", ("Test Findable.pdf", Text("%PDF")));
        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test Viewer", permissions = new[] { "files.view" } }));
        await admin.PostAsJsonAsync("/api/users", new { displayName = "Test Viewer", email = "test.viewer@example.test", isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" });
        var viewer = app.Client();
        await viewer.PostAsJsonAsync("/api/auth/login", new { email = "test.viewer@example.test", password = "test-password-2" });

        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync("/api/files/upload", Form(null, "new", ("Test No.txt", Text("x"))))).StatusCode);
        var hits = await Json(await viewer.GetAsync("/api/search?q=Test Findable.pdf"));
        var hit = hits.EnumerateArray().Single(h => h.GetProperty("kind").GetString() == "file");
        Assert.True(hit.GetProperty("exact").GetBoolean());
        var id = hit.GetProperty("path").GetString()!.Split('/').Last();
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync($"/api/files/{id}/download")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.DeleteAsync($"/api/files/{id}")).StatusCode);
    }

    [Fact]
    public async Task Deleting_a_folder_removes_everything_inside_including_stored_bytes()
    {
        var c = await app.SetupAdminAsync();
        await Upload(c, null, "new", ("Test Gone/Deep/Test File.txt", Text("bytes")));
        var before = Directory.Exists(TestApp.StoragePath) ? Directory.GetFiles(TestApp.StoragePath, "*", SearchOption.AllDirectories).Length : 0;
        var folder = (await Json(await c.GetAsync("/api/files/browse"))).GetProperty("folders")[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/files/folders/{folder}")).StatusCode);
        Assert.Equal(0, (await Json(await c.GetAsync("/api/files/browse"))).GetProperty("folders").GetArrayLength());
        Assert.Equal(before - 1, Directory.GetFiles(TestApp.StoragePath, "*", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public async Task Document_server_connector_answers_not_configured_until_set()
    {
        var c = await app.SetupAdminAsync();
        var id = (await Upload(c, null, "new", ("Test Edit.xlsx", Text("x"))))[0].GetProperty("fileId").GetGuid();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await c.GetAsync($"/api/files/{id}/editor")).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await app.CreateClient().GetAsync($"/api/onlyoffice/content/{id}?t=x")).StatusCode);
    }

    [Fact]
    public async Task Document_server_connector_signs_configs_and_checks_every_token()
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
        var id = (await Upload(c, null, "new", ("Test Edit.xlsx", Text("bytes-v1"))))[0].GetProperty("fileId").GetGuid();

        var ed = await Json(await c.GetAsync($"/api/files/{id}/editor"));
        var cfg = ed.GetProperty("config");
        Assert.Equal("cell", cfg.GetProperty("documentType").GetString());
        Assert.Equal("Test Edit.xlsx", cfg.GetProperty("document").GetProperty("title").GetString());
        Assert.NotNull(Jwt.Verify(cfg.GetProperty("token").GetString(), secret));
        Assert.Null(Jwt.Verify(cfg.GetProperty("token").GetString(), "wrong-secret"));

        var url = new Uri(cfg.GetProperty("document").GetProperty("url").GetString()!);
        var anon = configured.CreateClient();
        Assert.Equal("bytes-v1", await (await anon.GetAsync(url.PathAndQuery)).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync($"/api/onlyoffice/content/{id}?t=forged")).StatusCode);

        var cbUrl = new Uri(cfg.GetProperty("editorConfig").GetProperty("callbackUrl").GetString()!).PathAndQuery;
        var unsigned = await anon.PostAsJsonAsync(cbUrl, new { status = 2, url = "https://docs.example.test/out.xlsx" });
        Assert.Equal(HttpStatusCode.Unauthorized, unsigned.StatusCode);

        var foreign = await anon.PostAsJsonAsync(cbUrl, new { token = Jwt.Sign(new { status = 2, url = "https://evil.example.test/out.xlsx" }, secret) });
        Assert.Equal(1, (await Json(foreign)).GetProperty("error").GetInt32());

        var editing = await anon.PostAsJsonAsync(cbUrl, new { token = Jwt.Sign(new { status = 1 }, secret) });
        Assert.Equal(0, (await Json(editing)).GetProperty("error").GetInt32());
        Assert.Equal(1, (await Json(await c.GetAsync($"/api/files/{id}"))).GetProperty("file").GetProperty("version").GetInt32());

        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync($"/api/onlyoffice/callback/{id}?t=forged", new { })).StatusCode);
    }

    [Fact]
    public async Task A_blank_form_opens_read_only_in_the_editor_and_filling_edits_a_copy()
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
        foreach (var name in new[] { "Test Blank.docx", "Test Blank.xlsx", "Test Blank.pdf" })
        {
            var up = new MultipartFormDataContent { { new ByteArrayContent(Text("blank-v1")), "file", name }, { new StringContent($"Test {name}"), "title" }, { new StringContent("general"), "kind" } };
            var made = await c.PostAsync("/api/forms", up);
            Assert.Equal(HttpStatusCode.Created, made.StatusCode);
            var t = (await Json(made)).GetProperty("id").GetGuid();
            var blankFile = (await Json(await c.GetAsync($"/api/forms/{t}"))).GetProperty("template").GetProperty("fileId").GetGuid();
            string Mode(JsonElement e) => e.GetProperty("config").GetProperty("editorConfig").GetProperty("mode").GetString()!;
            // opening the blank never edits it; only the deliberate Edit the blank does
            Assert.Equal("view", Mode(await Json(await c.GetAsync($"/api/files/{blankFile}/editor"))));
            Assert.Equal("edit", Mode(await Json(await c.GetAsync($"/api/files/{blankFile}/editor?edit=blank"))));
            // filling makes a copy that opens for editing; saving it leaves the blank as it was
            var fill = await Json(await c.PostAsJsonAsync($"/api/forms/{t}/fill", new { }));
            var copyFile = fill.GetProperty("fileId").GetGuid();
            Assert.NotEqual(blankFile, copyFile);
            Assert.Equal("edit", Mode(await Json(await c.GetAsync($"/api/files/{copyFile}/editor"))));
            var filled = fill.GetProperty("id").GetGuid();
            Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/forms/filled/{filled}/version", new MultipartFormDataContent { { new ByteArrayContent(Text("filled-1")), "file", name } })).StatusCode);
            Assert.Equal("blank-v1", await c.GetStringAsync($"/api/forms/{t}/content"));
            Assert.Equal(1, (await Json(await c.GetAsync($"/api/forms/{t}"))).GetProperty("template").GetProperty("version").GetInt32());
            // and the blank is reused: a second copy starts from the blank again
            var again = await Json(await c.PostAsJsonAsync($"/api/forms/{t}/fill", new { }));
            Assert.Equal("blank-v1", await c.GetStringAsync($"/api/forms/filled/{again.GetProperty("id").GetGuid()}/content"));
        }
    }

    [Fact]
    public void Csv_parser_handles_quotes_and_line_breaks()
    {
        var rows = Previews.ParseCsv("a,\"b\nc\",d\r\n1,2,3", 10, out var truncated);
        Assert.False(truncated);
        Assert.Equal(new[] { "a", "b\nc", "d" }, rows[0]);
        Assert.Equal(new[] { "1", "2", "3" }, rows[1]);
    }

    [Fact]
    public async Task A_Word_document_can_be_opened_view_only_and_that_view_cannot_save()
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
        var id = (await Upload(c, null, "new", ("WIN-RPN-001.docx", Text("word-bytes"))))[0].GetProperty("fileId").GetGuid();

        var editing = await Json(await c.GetAsync($"/api/files/{id}/editor"));
        Assert.Equal("edit", editing.GetProperty("config").GetProperty("editorConfig").GetProperty("mode").GetString());
        Assert.True(editing.GetProperty("config").GetProperty("editorConfig").TryGetProperty("callbackUrl", out _));

        var view = await Json(await c.GetAsync($"/api/files/{id}/editor?view=1"));
        var cfg = view.GetProperty("config");
        Assert.Equal("word", cfg.GetProperty("documentType").GetString());
        Assert.Equal("view", cfg.GetProperty("editorConfig").GetProperty("mode").GetString());
        Assert.False(cfg.GetProperty("document").GetProperty("permissions").GetProperty("edit").GetBoolean());
        Assert.False(cfg.GetProperty("editorConfig").TryGetProperty("callbackUrl", out _));
        Assert.False(view.GetProperty("savesInPlace").GetBoolean());
        var url = new Uri(cfg.GetProperty("document").GetProperty("url").GetString()!);
        Assert.Equal("word-bytes", await (await configured.CreateClient().GetAsync(url.PathAndQuery)).Content.ReadAsStringAsync());
        Assert.Equal(1, (await Json(await c.GetAsync($"/api/files/{id}"))).GetProperty("file").GetProperty("version").GetInt32());

        var wi = new MultipartFormDataContent
        {
            { new StringContent("WIN-RPN-001"), "number" }, { new StringContent("WIN-RPN-001"), "title" }, { new StringContent("A"), "revision" },
            { new ByteArrayContent(Text("wi-word")), "file", "WIN-RPN-001.docx" },
        };
        var made = await c.PostAsync("/api/eng/wi", wi);
        Assert.Equal(HttpStatusCode.Created, made.StatusCode);
        var wiId = (await Json(made)).GetProperty("id").GetGuid();
        var wiView = await Json(await c.GetAsync($"/api/eng/wi/{wiId}/editor"));
        Assert.Equal("view", wiView.GetProperty("config").GetProperty("editorConfig").GetProperty("mode").GetString());
        Assert.False(wiView.GetProperty("config").GetProperty("document").GetProperty("permissions").GetProperty("edit").GetBoolean());
        Assert.False(wiView.GetProperty("config").GetProperty("editorConfig").TryGetProperty("callbackUrl", out _));
        var wiUrl = new Uri(wiView.GetProperty("config").GetProperty("document").GetProperty("url").GetString()!);
        Assert.Equal("wi-word", await (await configured.CreateClient().GetAsync(wiUrl.PathAndQuery)).Content.ReadAsStringAsync());
    }
}
