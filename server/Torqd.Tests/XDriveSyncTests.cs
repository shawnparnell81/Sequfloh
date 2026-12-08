using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Sync;

namespace Torqd.Tests;

[Collection("db")]
public class XDriveSyncTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    private static byte[] Text(string s) => Encoding.UTF8.GetBytes(s);
    private static string Sha(byte[] b) => Convert.ToHexStringLower(SHA256.HashData(b));

    private async Task<(HttpClient admin, HttpClient sync)> SetupAsync(bool enable = true)
    {
        var admin = await app.SetupAdminAsync();
        var k = await admin.PostAsync("/api/admin/xdrive/key", null);
        Assert.Equal(HttpStatusCode.OK, k.StatusCode);
        var key = (await Json(k)).GetProperty("key").GetString()!;
        if (enable) Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/api/admin/xdrive", new { enabled = true })).StatusCode);
        return (admin, SyncClient(key));
    }

    private HttpClient SyncClient(string key)
    {
        var c = app.CreateClient();
        c.DefaultRequestHeaders.Add("X-Torqd", "1");
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        return c;
    }

    private static readonly Guid Run = Guid.NewGuid();

    private static async Task<JsonElement> Check(HttpClient c, string target, string path, byte[]? bytes, DateTime modified, bool withHash = true, bool dryRun = false, long? size = null, Guid? runId = null)
    {
        var r = await c.PostAsJsonAsync("/api/xdrive/check", new
        {
            runId = runId ?? Run, kind = "scan", computer = "TEST-PC", dryRun,
            items = new[] { new { target, path, size = size ?? bytes?.LongLength ?? 0, modified, sha256 = withHash && bytes is not null ? Sha(bytes) : null } },
        });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await Json(r)).GetProperty("results")[0];
    }

    private static async Task<JsonElement> Upload(HttpClient c, string target, string path, byte[] bytes, DateTime modified, Guid? runId = null)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(target), "target" }, { new StringContent(path), "path" }, { new StringContent(bytes.Length.ToString()), "size" },
            { new StringContent(modified.ToString("O")), "modified" }, { new StringContent(Sha(bytes)), "sha256" }, { new StringContent((runId ?? Run).ToString()), "runId" },
            { new StringContent("scan"), "kind" }, { new ByteArrayContent(bytes), "file", Path.GetFileName(path) },
        };
        var r = await c.PostAsync("/api/xdrive/upload", form);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return await Json(r);
    }

    private T Db<T>(Func<TorqdDb, T> f)
    {
        using var scope = app.Services.CreateScope();
        return f(scope.ServiceProvider.GetRequiredService<TorqdDb>());
    }

    private async Task<string> CurrentSha(Guid fileId) => await Task.FromResult(Db(db =>
        db.FileVersions.Where(v => v.FileId == fileId && db.Files.Any(f => f.Id == fileId && f.CurrentVersion == v.Number)).Select(v => v.Sha256).First()));

    [Fact]
    public async Task The_endpoint_needs_the_right_key_and_the_tick_box_on()
    {
        var (admin, sync) = await SetupAsync(enable: false);
        Assert.Equal(HttpStatusCode.Forbidden, (await sync.GetAsync("/api/xdrive/ping")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/api/admin/xdrive", new { enabled = true })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await sync.GetAsync("/api/xdrive/ping")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SyncClient("xds_wrong").GetAsync("/api/xdrive/ping")).StatusCode);
        var none = app.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await none.GetAsync("/api/xdrive/ping")).StatusCode);

        // the key is never shown again and never stored as typed
        var page = await (await admin.GetAsync("/api/admin/xdrive")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("xds_", page);
        Assert.Contains("\"hasKey\":true", page);
        Assert.DoesNotContain(Db(db => db.Settings.Select(s => s.Value).ToList()), v => v.StartsWith("xds_"));

        // revoking stops the old key
        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync("/api/admin/xdrive/key")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await sync.GetAsync("/api/xdrive/ping")).StatusCode);

        // only someone with settings.manage reaches the admin side
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Client().GetAsync("/api/admin/xdrive")).StatusCode);
    }

    [Fact]
    public async Task A_new_file_lands_in_the_matching_folders_with_exact_names_and_shows_in_the_history_as_the_sync()
    {
        var (admin, sync) = await SetupAsync();
        var bytes = Text("procedure text");
        var path = "ISO Compliance Documents/07_Quality_Logs/LST-NCR-001 - NCR Log - Rev A.xlsx";
        var when = DateTime.UtcNow.AddMinutes(-5);
        Assert.Equal("new", (await Check(sync, "files", path, bytes, when)).GetProperty("action").GetString());
        var up = await Upload(sync, "files", path, bytes, when);
        Assert.Equal("added", up.GetProperty("outcome").GetString());
        var id = up.GetProperty("id").GetGuid();

        var names = Db(db => db.Folders.OrderBy(f => f.CreatedAt).Select(f => f.Name).ToList());
        Assert.Equal(["ISO Compliance Documents", "07_Quality_Logs"], names);
        var file = Db(db => db.Files.First(f => f.Id == id));
        Assert.Equal("LST-NCR-001 - NCR Log - Rev A.xlsx", file.Name);
        Assert.Equal(1, file.CurrentVersion);

        var history = await Json(await admin.GetAsync($"/api/history?type=file&id={id}"));
        Assert.Contains(history.EnumerateArray(), h => h.ToString().Contains("X: Drive sync"));

        // the next pass finds it already there
        Assert.Equal("unchanged", (await Check(sync, "files", path, bytes, when)).GetProperty("action").GetString());
        Assert.Equal("unchanged", (await Upload(sync, "files", path, bytes, when)).GetProperty("outcome").GetString());
        Assert.Equal(1, Db(db => db.Files.Count()));

        // the log shows the run
        var log = await Json(await admin.GetAsync("/api/admin/xdrive"));
        Assert.Equal(1, log.GetProperty("runs")[0].GetProperty("added").GetInt32());
    }

    [Fact]
    public async Task Files_and_drawings_already_in_the_app_are_recognized_and_not_copied_again()
    {
        var (admin, sync) = await SetupAsync();
        // a file already in the app, put there by the File Room upload, under an existing folder whose name differs only in case
        var bytes = Text("existing blank form");
        var form = new MultipartFormDataContent { { new StringContent("new"), "mode" }, { new ByteArrayContent(bytes), "files", "FRM-QA-001.docx" }, { new StringContent("ISO Compliance documents/03_Blank_Forms_Templates/FRM-QA-001.docx"), "paths" } };
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync("/api/files/upload", form)).StatusCode);
        var xPath = "ISO Compliance Documents/03_Blank_Forms_Templates/FRM-QA-001.docx";
        Assert.Equal("need-hash", (await Check(sync, "files", xPath, bytes, DateTime.UtcNow, withHash: false)).GetProperty("action").GetString());
        Assert.Equal("unchanged", (await Check(sync, "files", xPath, bytes, DateTime.UtcNow)).GetProperty("action").GetString());
        Assert.Equal("unchanged", (await Upload(sync, "files", xPath, bytes, DateTime.UtcNow)).GetProperty("outcome").GetString());
        Assert.Equal(1, Db(db => db.Files.Count()));
        Assert.Equal(2, Db(db => db.Folders.Count()));

        // a drawing already in the app, in nested drawing folders like the X: drive
        Guid top, sub;
        var r1 = await admin.PostAsJsonAsync("/api/eng/drawings/folders", new { name = "CSA Drawings" });
        top = (await Json(r1)).GetProperty("id").GetGuid();
        var r2 = await admin.PostAsJsonAsync("/api/eng/drawings/folders", new { name = "SENSEN", parentId = top });
        sub = (await Json(r2)).GetProperty("id").GetGuid();
        var pdf = Text("%PDF-1.4 drawing 1001");
        var di = new MultipartFormDataContent { { new StringContent("Released"), "status" }, { new StringContent(sub.ToString()), "folderId" }, { new StringContent("1001"), "numbers" }, { new StringContent(""), "revisions" }, { new ByteArrayContent(pdf), "files", "1001.pdf" } };
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync("/api/eng/drawings/import", di)).StatusCode);
        Assert.Equal("unchanged", (await Check(sync, "drawings", "CSA Drawings/SENSEN/1001.pdf", pdf, DateTime.UtcNow, withHash: false)).GetProperty("action").GetString());
        Assert.Equal(1, Db(db => db.Drawings.Count()));

        // a new drawing file creates a drawing named after the file, in the same folders, with a blank revision
        var pdf2 = Text("%PDF-1.4 drawing 1002");
        Assert.Equal("new", (await Check(sync, "drawings", "CSA Drawings/SENSEN/1002/1002.pdf", pdf2, DateTime.UtcNow)).GetProperty("action").GetString());
        Assert.Equal("added", (await Upload(sync, "drawings", "CSA Drawings/SENSEN/1002/1002.pdf", pdf2, DateTime.UtcNow)).GetProperty("outcome").GetString());
        var d = Db(db => db.Drawings.Include(x => x.Revisions).First(x => x.DrawingNumber == "1002"));
        Assert.Equal("", d.Revisions.Single().Revision);
        Assert.Equal("1002.pdf", d.Revisions.Single().FileName);
        Assert.Equal("1002", Db(db => db.DrawingFolders.First(f => f.Id == d.FolderId).Name));

        // a changed drawing is never revised on its own
        var changed = Text("%PDF-1.4 drawing 1001 changed on X");
        Assert.Equal("review", (await Upload(sync, "drawings", "CSA Drawings/SENSEN/1001.pdf", changed, DateTime.UtcNow)).GetProperty("outcome").GetString());
        Assert.Equal(1, Db(db => db.DrawingRevisions.Count(r => r.FileName == "1001.pdf")));

        // Fuel Pump drawings outside the ALL folder stay out, and temp files are never sent
        Assert.Equal("skipped", (await Check(sync, "drawings", "Fuel Pump Drawings/NAPA/P100.pdf", pdf, DateTime.UtcNow)).GetProperty("action").GetString());
        Assert.Equal("skipped", (await Check(sync, "files", "ISO Compliance Documents/~$FRM-QA-001.docx", bytes, DateTime.UtcNow)).GetProperty("action").GetString());
        Assert.Equal("skipped", (await Check(sync, "files", "ISO Compliance Documents/Thumbs.db", bytes, DateTime.UtcNow)).GetProperty("action").GetString());
        Assert.Equal("skipped", (await Check(sync, "files", "ISO Compliance Documents/work.tmp", bytes, DateTime.UtcNow)).GetProperty("action").GetString());

        // other Engineering folders aren't in the app yet and must not be created
        Assert.Equal("skipped", (await Check(sync, "files", "Part Drawings/CSA Drawings/1001.pdf", bytes, DateTime.UtcNow)).GetProperty("action").GetString());
        Assert.Equal("skipped", (await Upload(sync, "files", "Part Drawings/CSA Drawings/1001.pdf", bytes, DateTime.UtcNow)).GetProperty("outcome").GetString());
        Assert.Equal(0, Db(db => db.Folders.Count(f => f.NameKey == "part drawings")));
    }

    [Fact]
    public async Task A_changed_file_updates_the_same_record_and_master_files_and_procedures_keep_their_version()
    {
        var (_, sync) = await SetupAsync();
        var t0 = DateTime.UtcNow.AddMinutes(-30);
        var path = "ISO Compliance Documents/06_Test_Data_Projects/Plan.xlsx";
        var id = (await Upload(sync, "files", path, Text("v1"), t0)).GetProperty("id").GetGuid();
        var up = await Upload(sync, "files", path, Text("v2 changed"), t0.AddMinutes(10));
        Assert.Equal("updated", up.GetProperty("outcome").GetString());
        Assert.Equal(id, up.GetProperty("id").GetGuid());
        Assert.Equal(2, Db(db => db.Files.First(f => f.Id == id).CurrentVersion));
        Assert.Equal(Sha(Text("v2 changed")), await CurrentSha(id));

        // Procedures save in place: same version number
        var proc = "ISO Compliance documents/02_Procedures/Procedures/PRO-QA-001 - Control of Documents.docx";
        var pid = (await Upload(sync, "files", proc, Text("p1"), t0)).GetProperty("id").GetGuid();
        Assert.Equal("updated", (await Upload(sync, "files", proc, Text("p2 edited"), t0.AddMinutes(10))).GetProperty("outcome").GetString());
        var pf = Db(db => db.Files.First(f => f.Id == pid));
        Assert.Equal(1, pf.CurrentVersion);
        Assert.Equal(1, Db(db => db.FileVersions.Count(v => v.FileId == pid)));
        Assert.Equal(Sha(Text("p2 edited")), await CurrentSha(pid));
    }

    [Fact]
    public async Task Nothing_in_the_app_is_ever_deleted_and_a_file_removed_in_the_app_is_not_added_back()
    {
        var (admin, sync) = await SetupAsync();
        var t0 = DateTime.UtcNow.AddMinutes(-30);
        var keep = (await Upload(sync, "files", "ISO Compliance Documents/Projects/Keep.pdf", Text("keep"), t0)).GetProperty("id").GetGuid();
        var gone = (await Upload(sync, "files", "ISO Compliance Documents/Projects/Gone.pdf", Text("gone"), t0)).GetProperty("id").GetGuid();

        // a later pass that no longer lists Keep.pdf (deleted on X:) leaves it alone: the sync has no way to delete
        var end = await sync.PostAsJsonAsync($"/api/xdrive/runs/{Guid.NewGuid()}/end", new { scanned = 1, errors = Array.Empty<object>() });
        Assert.Equal(HttpStatusCode.OK, end.StatusCode);
        Assert.True(Db(db => db.Files.Any(f => f.Id == keep)));

        // someone deletes Gone.pdf in the app: the sync doesn't put it back, and flags it
        Assert.True((await admin.DeleteAsync($"/api/files/{gone}")).IsSuccessStatusCode);
        Assert.False(Db(db => db.Files.Any(f => f.Id == gone)));
        Assert.Equal("review", (await Upload(sync, "files", "ISO Compliance Documents/Projects/Gone.pdf", Text("gone"), t0)).GetProperty("outcome").GetString());
        Assert.Equal(1, Db(db => db.Files.Count()));
        var log = await Json(await admin.GetAsync("/api/admin/xdrive"));
        Assert.Contains(log.GetProperty("flagged").EnumerateArray(), f => f.GetProperty("path").GetString() == "ISO Compliance Documents/Projects/Gone.pdf");
    }

    [Fact]
    public async Task A_locked_validation_or_development_form_is_never_overwritten()
    {
        var (admin, sync) = await SetupAsync();
        var t0 = DateTime.UtcNow.AddMinutes(-30);

        // a File Room file the lock marked
        var path = "ISO Compliance Documents/Quality/Locked/FRM-VAL-001 CSA Validation - 1001.xlsx";
        var id = (await Upload(sync, "files", path, Text("filled and submitted"), t0)).GetProperty("id").GetGuid();
        Db(db => db.Database.ExecuteSqlRaw("update files set \"LockedAt\" = now() where \"Id\" = {0}", id));
        var up = await Upload(sync, "files", path, Text("someone changed the X: copy"), t0.AddMinutes(10));
        Assert.Equal("locked", up.GetProperty("outcome").GetString());
        Assert.Equal(Sha(Text("filled and submitted")), await CurrentSha(id));
        Assert.Equal(1, Db(db => db.Files.First(f => f.Id == id).CurrentVersion));

        // a File Room file saved from a locked filled form
        var path2 = "ISO Compliance Documents/Quality/Locked/Saved copy.xlsx";
        var id2 = (await Upload(sync, "files", path2, Text("saved copy"), t0)).GetProperty("id").GetGuid();
        Db(db =>
        {
            var blank = new StoredFile { Name = "FRM-VAL-001.xlsx", NameKey = "frm-val-001.xlsx", Scope = FileScope.Form, CurrentVersion = 1 };
            db.Files.Add(blank);
            var t = new FormTemplate { Title = "FRM-VAL-001", TitleKey = "frm-val-001", Kind = FormKind.Validation, FileId = blank.Id };
            db.FormTemplates.Add(t);
            var filled = new FilledForm { TemplateId = t.Id, FileId = blank.Id, SavedFileId = id2, Status = FilledStatus.Submitted };
            db.FilledForms.Add(filled);
            Torqd.Api.Services.RecordLock.LockFilledAsync(db, filled, "System").GetAwaiter().GetResult();
            return db.SaveChanges();
        });
        Assert.Equal("locked", (await Upload(sync, "files", path2, Text("changed on X"), t0.AddMinutes(10))).GetProperty("outcome").GetString());
        Assert.Equal(Sha(Text("saved copy")), await CurrentSha(id2));

        // both are listed in the sync log
        var log = await Json(await admin.GetAsync("/api/admin/xdrive"));
        Assert.Equal(2, log.GetProperty("flagged").EnumerateArray().Count(f => f.GetProperty("outcome").GetString() == "locked"));
    }

    [Fact]
    public async Task A_new_validation_form_on_the_X_drive_also_goes_into_Filled_Forms_locked_and_later_X_changes_never_touch_it()
    {
        var (_, sync) = await SetupAsync();
        var t0 = DateTime.UtcNow.AddMinutes(-30);
        var path = "ISO Compliance Documents/06_Test_Data_Projects/Validation Documents/CSA/FRM-VAL-001 CSA Validation - 1001.xlsx";
        var up = await Upload(sync, "files", path, Text("filled validation"), t0);
        Assert.Equal("added", up.GetProperty("outcome").GetString());
        var roomId = up.GetProperty("id").GetGuid();
        var filled = Db(db => db.FilledForms.Single());
        Assert.NotNull(filled.LockedAt);
        Assert.Equal("06_Test_Data_Projects / Validation Documents / CSA", filled.Reference);
        Assert.Equal(FormKind.Validation, Db(db => db.FormTemplates.First(t => t.Id == filled.TemplateId).Kind));
        Assert.Equal("FRM-VAL-001 CSA Validation - 1001.xlsx", Db(db => db.Files.First(f => f.Id == filled.FileId).Name));

        // a later change on the X: drive leaves both copies alone
        Assert.Equal("locked", (await Upload(sync, "files", path, Text("changed later"), t0.AddMinutes(10))).GetProperty("outcome").GetString());
        Assert.Equal(Sha(Text("filled validation")), await CurrentSha(roomId));
        Assert.Equal(1, Db(db => db.FilledForms.Count()));

        // a salt spray report goes into Filled Forms too, but isn't locked
        var salt = "ISO Compliance Documents/06_Test_Data_Projects/Salt_Spray_Test Reports/SS-100.pdf";
        Assert.Equal("added", (await Upload(sync, "files", salt, Text("salt"), t0)).GetProperty("outcome").GetString());
        Assert.Null(Db(db => db.FilledForms.Single(f => f.Reference!.Contains("Salt")).LockedAt));
    }

    [Fact]
    public async Task A_copy_edited_in_the_app_since_the_last_sync_is_flagged_not_overwritten()
    {
        var (admin, sync) = await SetupAsync();
        var t0 = DateTime.UtcNow.AddMinutes(-30);
        var path = "ISO Compliance Documents/Quality/Log.xlsx";
        var id = (await Upload(sync, "files", path, Text("x1"), t0)).GetProperty("id").GetGuid();

        // edited in the app
        var v = new MultipartFormDataContent { { new ByteArrayContent(Text("edited in app")), "file", "Log.xlsx" } };
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/files/{id}/versions", v)).StatusCode);

        // X: copy unchanged: nothing to do
        Assert.Equal("unchanged", (await Check(sync, "files", path, Text("x1"), t0)).GetProperty("action").GetString());
        // X: copy changed too: flagged, app copy kept
        var res = await Upload(sync, "files", path, Text("x2 on X"), t0.AddMinutes(20));
        Assert.Equal("conflict", res.GetProperty("outcome").GetString());
        Assert.Equal(Sha(Text("edited in app")), await CurrentSha(id));

        // a file that was never synced and is newer in the app than on X: is also left alone
        var form = new MultipartFormDataContent { { new StringContent("new"), "mode" }, { new ByteArrayContent(Text("app copy")), "files", "Other.xlsx" }, { new StringContent("ISO Compliance documents/Quality/Other.xlsx"), "paths" } };
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync("/api/files/upload", form)).StatusCode);
        Assert.Equal("conflict", (await Upload(sync, "files", "ISO Compliance Documents/Quality/Other.xlsx", Text("old X copy!"), DateTime.UtcNow.AddDays(-30))).GetProperty("outcome").GetString());

        var log = await Json(await admin.GetAsync("/api/admin/xdrive"));
        Assert.Equal(2, log.GetProperty("flagged").GetArrayLength());
    }

    [Fact]
    public async Task A_dry_run_changes_nothing()
    {
        var (_, sync) = await SetupAsync();
        Assert.Equal("new", (await Check(sync, "files", "ISO Compliance Documents/Projects/New.pdf", Text("n"), DateTime.UtcNow, dryRun: true)).GetProperty("action").GetString());
        Assert.Equal("skipped", (await Check(sync, "files", "ISO Compliance Documents/Projects/~$New.docx", Text("n"), DateTime.UtcNow, dryRun: true)).GetProperty("action").GetString());
        Assert.Equal(0, Db(db => db.XDriveItems.Count()));
        Assert.Equal(0, Db(db => db.XDriveRuns.Count()));
        Assert.Equal(0, Db(db => db.Files.Count()));
        Assert.Equal(0, Db(db => db.Folders.Count()));
    }

    [Fact]
    public async Task Checking_a_whole_batch_at_once_gives_the_same_answer_for_every_file_as_checking_them_one_at_a_time()
    {
        var (admin, sync) = await SetupAsync();
        var t0 = DateTime.UtcNow.AddHours(-2);
        var later = t0.AddMinutes(30);

        // files the sync itself put in the app (so each has a sync record)
        async Task<Guid> Synced(string path, string text, DateTime when)
        {
            var up = await Upload(sync, "files", path, Text(text), when);
            Assert.Equal("added", up.GetProperty("outcome").GetString());
            return up.GetProperty("id").GetGuid();
        }
        var same = "ISO Compliance Documents/Projects/Same.pdf";
        await Synced(same, "same", t0);
        var newerOnX = "ISO Compliance Documents/Projects/Newer on X.pdf";
        await Synced(newerOnX, "v1", t0);
        var lockedPath = "ISO Compliance Documents/Projects/Locked.pdf";
        var lockedId = await Synced(lockedPath, "locked v1", t0);
        Db(db => db.Database.ExecuteSqlRaw("update files set \"LockedAt\" = now() where \"Id\" = {0}", lockedId));
        var conflictPath = "ISO Compliance Documents/Projects/Conflict.pdf";
        var conflictId = await Synced(conflictPath, "c1", t0);
        var edited = new MultipartFormDataContent { { new ByteArrayContent(Text("edited in the app")), "file", "Conflict.pdf" } };
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/files/{conflictId}/versions", edited)).StatusCode);
        var gonePath = "ISO Compliance Documents/Projects/Gone.pdf";
        var goneId = await Synced(gonePath, "gone", t0);
        Assert.True((await admin.DeleteAsync($"/api/files/{goneId}")).IsSuccessStatusCode);

        // files put in the app by a person (no sync record)
        async Task InApp(string path, string text)
        {
            var form = new MultipartFormDataContent { { new StringContent("new"), "mode" }, { new ByteArrayContent(Text(text)), "files", Path.GetFileName(path) }, { new StringContent(path), "paths" } };
            Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync("/api/files/upload", form)).StatusCode);
        }
        var existing = "ISO Compliance Documents/03_Blank_Forms_Templates/FRM-QA-001.docx";
        await InApp("ISO Compliance documents/03_Blank_Forms_Templates/FRM-QA-001.docx", "blank");
        var valPath = "ISO Compliance Documents/06_Test_Data_Projects/Validation Documents/CSA/FRM-VAL-001 CSA Validation - 1001.xlsx";
        await Synced(valPath, "filled validation", t0);   // also a locked Filled Forms copy
        var proc = "ISO Compliance Documents/02_Procedures/Procedures/PRO-QA-001 - Control of Documents.docx";
        await Synced(proc, "p1", t0);

        // drawings
        var top = (await Json(await admin.PostAsJsonAsync("/api/eng/drawings/folders", new { name = "CSA Drawings" }))).GetProperty("id").GetGuid();
        var sub = (await Json(await admin.PostAsJsonAsync("/api/eng/drawings/folders", new { name = "SENSEN", parentId = top }))).GetProperty("id").GetGuid();
        var di = new MultipartFormDataContent { { new StringContent("Released"), "status" }, { new StringContent(sub.ToString()), "folderId" }, { new StringContent("1001"), "numbers" }, { new StringContent(""), "revisions" }, { new ByteArrayContent(Text("%PDF drawing")), "files", "1001.pdf" } };
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync("/api/eng/drawings/import", di)).StatusCode);

        var items = new List<SyncCheckItem>
        {
            new("files", same, Text("same").Length, t0, null),                                   // need-hash (same size)
            new("files", same, Text("same").Length, t0, Sha(Text("same"))),                      // unchanged
            new("files", same, Text("same").Length, t0, Sha(Text("other"))),                     // differs
            new("files", newerOnX, Text("v2 bigger").Length, later, null),                       // update
            new("files", lockedPath, Text("locked v2!").Length, later, null),                    // locked
            new("files", conflictPath, Text("c2 on X!").Length, later, null),                    // conflict
            new("files", gonePath, Text("gone").Length, t0, null),                               // review (deleted in app)
            new("files", existing, Text("blank").Length, t0, null),                              // need-hash, no sync record
            new("files", existing, Text("blank!").Length, later, null),                          // differs, no sync record
            new("files", valPath, Text("filled changed!").Length, later, null),                  // locked (Filled Forms)
            new("files", proc, Text("p2 edited!").Length, later, null),                          // procedures
            new("files", "ISO Compliance Documents/Projects/Brand new.pdf", 5, t0, null),        // new
            new("files", "ISO Compliance Documents/Projects", 0, t0, null),                      // a folder has that name
            new("files", "ISO Compliance Documents/Projects/~$Same.pdf", 1, t0, null),           // temp
            new("files", "Drawings Elsewhere/a.pdf", 1, t0, null),                               // outside ISO
            new("files", "ISO Compliance Documents/../x.pdf", 1, t0, null),                      // bad path
            new("other", "ISO Compliance Documents/a.pdf", 1, t0, null),                         // unknown target
            new("drawings", "CSA Drawings/SENSEN/1001.pdf", Text("%PDF drawing").Length, t0, null),
            new("drawings", "CSA Drawings/SENSEN/1001.pdf", 3, t0, null),
            new("drawings", "CSA Drawings/SENSEN/2002.pdf", 3, t0, null),
            new("drawings", "CSA Drawings/loose.pdf", 3, t0, null),
        };

        // old way: one file at a time, each with its own queries (what Upload still uses)
        var oneByOne = new List<(string, string?)>();
        using (var scope = app.Services.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<XDriveSync>();
            foreach (var i in items) { var d = await svc.DecideAsync(i, CancellationToken.None); oneByOne.Add((d.Action, d.Message)); }
        }

        async Task<List<(string, string?)>> Batch(bool dryRun)
        {
            var r = await sync.PostAsJsonAsync("/api/xdrive/check", new { runId = Run, kind = "scan", computer = "TEST-PC", dryRun, items });
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            return (await Json(r)).GetProperty("results").EnumerateArray().Select(x => (x.GetProperty("action").GetString()!, x.GetProperty("message").ValueKind == JsonValueKind.Null ? null : x.GetProperty("message").GetString())).ToList();
        }

        // a dry run answers the same, except "need-hash" becomes "would-check" (checked first: a real check writes sync records)
        var dry = await Batch(dryRun: true);
        Assert.Contains(oneByOne, x => x.Item1 == "need-hash");
        Assert.Equal(oneByOne.Select(x => x.Item1 == "need-hash" ? "would-check" : x.Item1), dry.Select(x => x.Item1));
        // and the spread of answers covers the cases that matter
        var actions = oneByOne.Select(x => x.Item1).ToHashSet();
        foreach (var a in new[] { "new", "update", "unchanged", "need-hash", "locked", "conflict", "review", "skipped", "error" }) Assert.Contains(a, actions);

        var batched = await Batch(dryRun: false);
        Assert.Equal(oneByOne, batched);
    }

    [Fact]
    public async Task A_new_work_instruction_file_lands_in_Files_and_in_the_matching_Work_instructions_folder()
    {
        var (_, sync) = await SetupAsync();
        var t0 = DateTime.UtcNow.AddMinutes(-20);
        var path = "ISO Compliance Documents/02_Procedures/TST _Work_Instructions/Batch/WIN-RPN-001.docx";
        var up = await Upload(sync, "files", path, Text("wi body"), t0);
        Assert.Equal("added", up.GetProperty("outcome").GetString());
        Assert.Contains("Work instructions", up.GetProperty("message").GetString());
        Assert.Equal("WIN-RPN-001.docx", Db(db => db.Files.Single().Name));
        Assert.Equal(["02_Procedures", "Batch", "ISO Compliance Documents", "TST _Work_Instructions"], Db(db => db.Folders.Select(f => f.Name).OrderBy(n => n).ToList()));
        var wi = Db(db => db.WorkInstructions.Include(w => w.Revisions).Single());
        Assert.Equal("WIN-RPN-001", wi.Number);
        Assert.Equal("WIN-RPN-001", wi.Title);
        Assert.Equal("Draft", wi.Status);
        Assert.Equal("", wi.Revisions.Single().Revision);
        Assert.Equal("WIN-RPN-001.docx", wi.Revisions.Single().FileName);
        Assert.Equal("Batch", Db(db => db.WorkInstructionFolders.Single(f => f.Id == wi.FolderId).Name));
        Assert.Equal("TST _Work_Instructions", Db(db => db.WorkInstructionFolders.Single(f => f.ParentId == null).Name));

        Assert.Equal("unchanged", (await Upload(sync, "files", path, Text("wi body"), t0)).GetProperty("outcome").GetString());
        Assert.Equal(1, Db(db => db.WorkInstructions.Count()));
        Assert.Equal("skipped", (await Check(sync, "files", "ISO Compliance Documents/02_Procedures/TST _Work_Instructions/~$WIN-RPN-001.docx", Text("tmp"), t0)).GetProperty("action").GetString());

        var later = await Upload(sync, "files", path, Text("wi body edited"), t0.AddMinutes(30));
        Assert.Equal("updated", later.GetProperty("outcome").GetString());
        var after = Db(db => db.WorkInstructions.Include(w => w.Revisions).Single());
        Assert.Equal("WIN-RPN-001", after.Number);
        Assert.Equal("WIN-RPN-001", after.Title);
        Assert.Equal("Draft", after.Status);
        Assert.Equal("", after.Revisions.Single().Revision);
        Assert.Equal("WIN-RPN-001.docx", after.Revisions.Single().FileName);
        Assert.Equal(Text("wi body edited").Length, after.Revisions.Single().Size);
    }

    [Fact]
    public async Task An_existing_work_instruction_is_matched_by_number_and_folder_and_is_not_duplicated_or_renamed()
    {
        var (admin, sync) = await SetupAsync();
        var folder = (await Json(await admin.PostAsJsonAsync("/api/eng/wi/folders", new { name = "TST _Work_Instructions" }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/eng/wi/folders", new { name = "RPN_Work_Instructions" })).StatusCode);
        var form = new MultipartFormDataContent
        {
            { new StringContent("WIN-KEEP-1"), "number" }, { new StringContent("Keep this title"), "title" }, { new StringContent("C"), "revision" },
            { new StringContent(folder.ToString()), "folderId" }, { new ByteArrayContent(Text("original wi")), "file", "WIN-KEEP-1.docx" },
        };
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsync("/api/eng/wi", form)).StatusCode);
        Db(db => db.Database.ExecuteSqlRaw("update work_instructions set \"Status\" = 'Released' where \"Number\" = 'WIN-KEEP-1'"));

        var path = "ISO Compliance Documents/02_Procedures/TST _Work_Instructions/WIN-KEEP-1.docx";
        var older = await Upload(sync, "files", path, Text("old x copy"), DateTime.UtcNow.AddDays(-2));
        Assert.Equal("added", older.GetProperty("outcome").GetString());
        Assert.Contains("wasn't overwritten", older.GetProperty("message").GetString());
        var kept = Db(db => db.WorkInstructions.Include(w => w.Revisions).Single());
        Assert.Equal("Keep this title", kept.Title);
        Assert.Equal("C", kept.Revisions.Single().Revision);
        Assert.Equal("Released", kept.Status);
        Assert.Equal("WIN-KEEP-1.docx", kept.Revisions.Single().FileName);
        Assert.Equal(Text("original wi").Length, kept.Revisions.Single().Size);

        var newer = await Upload(sync, "files", path, Text("new x copy!!"), DateTime.UtcNow.AddMinutes(5));
        Assert.Equal("updated", newer.GetProperty("outcome").GetString());
        var updated = Db(db => db.WorkInstructions.Include(w => w.Revisions).Single());
        Assert.Equal("WIN-KEEP-1", updated.Number);
        Assert.Equal("Keep this title", updated.Title);
        Assert.Equal("Released", updated.Status);
        Assert.Equal("C", updated.Revisions.Single().Revision);
        Assert.Equal("WIN-KEEP-1.docx", updated.Revisions.Single().FileName);
        Assert.Single(updated.Revisions);
        Assert.Equal(Text("new x copy!!").Length, updated.Revisions.Single().Size);
        Assert.Equal(folder, updated.FolderId);

        var dup = await Upload(sync, "files", "ISO Compliance Documents/02_Procedures/RPN_Work_Instructions/WIN-KEEP-1.docx", Text("other folder"), DateTime.UtcNow);
        Assert.Contains("another folder", dup.GetProperty("message").GetString());
        Assert.Equal(1, Db(db => db.WorkInstructions.Count()));
        Assert.Equal(folder, Db(db => db.WorkInstructions.Single().FolderId));
    }

    [Fact]
    public async Task A_file_already_in_the_File_Room_gains_a_work_instruction_without_a_new_version()
    {
        var (admin, sync) = await SetupAsync();
        var bytes = Text("already in files");
        var form = new MultipartFormDataContent
        {
            { new StringContent("new"), "mode" }, { new ByteArrayContent(bytes), "files", "WIN-HAVE-1.docx" },
            { new StringContent("ISO Compliance documents/02_Procedures/TST _Work_Instructions/WIN-HAVE-1.docx"), "paths" },
        };
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync("/api/files/upload", form)).StatusCode);
        var path = "ISO Compliance Documents/02_Procedures/TST _Work_Instructions/WIN-HAVE-1.docx";
        Assert.Equal("update", (await Check(sync, "files", path, bytes, DateTime.UtcNow)).GetProperty("action").GetString());
        var up = await Upload(sync, "files", path, bytes, DateTime.UtcNow);
        Assert.Equal("added", up.GetProperty("outcome").GetString());
        var file = Db(db => db.Files.Single(f => f.Name == "WIN-HAVE-1.docx"));
        Assert.Equal(1, file.CurrentVersion);
        var wi = Db(db => db.WorkInstructions.Include(w => w.Revisions).Single());
        Assert.Equal("WIN-HAVE-1", wi.Number);
        Assert.Equal("", wi.Revisions.Single().Revision);
        Assert.Equal("TST _Work_Instructions", Db(db => db.WorkInstructionFolders.Single(f => f.Id == wi.FolderId).Name));
        Assert.Equal("unchanged", (await Check(sync, "files", path, bytes, DateTime.UtcNow)).GetProperty("action").GetString());
        Assert.Equal(1, Db(db => db.WorkInstructions.Count()));
    }

    [Fact]
    public async Task Listed_X_folders_are_copied_and_an_unknown_name_is_reported()
    {
        var (_, sync) = await SetupAsync();
        var when = DateTime.UtcNow.AddMinutes(-5);
        var ctw = await Check(sync, "files", "CTW Automation/Notes.txt", Text("n"), when);
        Assert.Equal("skipped", ctw.GetProperty("action").GetString());
        Assert.Contains("CTW Automation", ctw.GetProperty("message").GetString());
        Assert.Equal("added", (await Upload(sync, "files", "product Engineering Documentation/Spec.pdf", Text("s"), when)).GetProperty("outcome").GetString());
        Assert.Equal("product Engineering Documentation", Db(db => db.Folders.Single(f => f.ParentId == null && f.NameKey == "product engineering documentation").Name));
        var photo = await Check(sync, "files", "NAPA Air suspension Engineering proof/Photo.jpg", Text("p"), when);
        Assert.Equal("skipped", photo.GetProperty("action").GetString());
        Assert.Contains("Pictures", photo.GetProperty("message").GetString());
        Assert.Equal("new", (await Check(sync, "files", "NAPA Air suspension Engineering proof/Proof.pdf", Text("p"), when)).GetProperty("action").GetString());
        var skipped = await Check(sync, "files", "Not A Real Folder/a.txt", Text("x"), when);
        Assert.Equal("skipped", skipped.GetProperty("action").GetString());
        Assert.Contains("Not A Real Folder", skipped.GetProperty("message").GetString());
        var drawings = await Check(sync, "files", "Part drawings/CSA/1.pdf", Text("d"), when);
        Assert.Equal("skipped", drawings.GetProperty("action").GetString());
        Assert.Contains("Drawings", drawings.GetProperty("message").GetString());
        Assert.Equal(0, Db(db => db.Folders.Count(f => f.NameKey == "not a real folder" || f.NameKey == "part drawings")));
    }

    [Fact]
    public async Task A_drawing_already_in_the_app_is_not_imported_again_and_a_changed_one_is_left_alone()
    {
        var (admin, sync) = await SetupAsync();
        var top = (await Json(await admin.PostAsJsonAsync("/api/eng/drawings/folders", new { name = "CSA Drawings" }))).GetProperty("id").GetGuid();
        var pdf = Text("%PDF existing 1001");
        var di = new MultipartFormDataContent
        {
            { new StringContent("Released"), "status" }, { new StringContent(top.ToString()), "folderId" }, { new StringContent("1001"), "numbers" },
            { new StringContent("B"), "revisions" }, { new ByteArrayContent(pdf), "files", "1001.pdf" },
        };
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync("/api/eng/drawings/import", di)).StatusCode);

        Assert.Equal("unchanged", (await Check(sync, "drawings", "CSA Drawings/1001.pdf", pdf, DateTime.UtcNow, withHash: false)).GetProperty("action").GetString());
        var changed = await Upload(sync, "drawings", "CSA Drawings/1001.pdf", Text("%PDF changed on X"), DateTime.UtcNow);
        Assert.Equal("review", changed.GetProperty("outcome").GetString());
        var d = Db(db => db.Drawings.Include(x => x.Revisions).Single());
        Assert.Equal("1001", d.DrawingNumber);
        Assert.Equal("B", d.Revisions.Single().Revision);
        Assert.Equal("1001.pdf", d.Revisions.Single().FileName);
        Assert.Equal(pdf.Length, d.Revisions.Single().Size);

        var cad = await Upload(sync, "drawings", "CSA Drawings/1001.dwg", Text("dwg-bytes"), DateTime.UtcNow);
        Assert.Equal("skipped", cad.GetProperty("outcome").GetString());
        Assert.Contains("CAD", cad.GetProperty("message").GetString());
        Assert.Equal(1, Db(db => db.Drawings.Count()));

        Assert.Equal("added", (await Upload(sync, "drawings", "CSA Drawings/1003.pdf", Text("%PDF new 1003"), DateTime.UtcNow)).GetProperty("outcome").GetString());
        var added = Db(db => db.Drawings.Include(x => x.Revisions).Single(x => x.DrawingNumber == "1003"));
        Assert.Equal("", added.Revisions.Single().Revision);
        Assert.Equal("1003.pdf", added.Revisions.Single().FileName);
        Assert.Equal(2, Db(db => db.Drawings.Count()));
    }

    private static async Task<JsonElement> Folders(HttpClient c, bool dryRun, params (string target, string path)[] folders)
    {
        var r = await c.PostAsJsonAsync("/api/xdrive/folders", new
        {
            runId = Guid.NewGuid(), kind = "scan", computer = "TEST-PC", dryRun,
            folders = folders.Select(f => new { target = f.target, path = f.path }).ToArray(),
        });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return await Json(r);
    }

    [Fact]
    public async Task Empty_folders_are_created_with_the_X_names_and_existing_folders_are_left_as_they_are()
    {
        var (admin, sync) = await SetupAsync();
        var made = await admin.PostAsJsonAsync("/api/files/folders", new { name = "ctw automation" });
        Assert.Equal(HttpStatusCode.Created, made.StatusCode);
        var keep = await admin.PostAsJsonAsync("/api/files/folders", new { name = "Templates" });
        Assert.Equal(HttpStatusCode.Created, keep.StatusCode);
        var family = await admin.PostAsJsonAsync("/api/eng/drawings/folders", new { name = "CSA Drawings" });
        Assert.Equal(HttpStatusCode.OK, family.StatusCode);

        var dry = await Folders(sync, dryRun: true,
            ("files", "Quality Assurance Documentation/Empty/Nested"),
            ("files", "CTW Automation/Empty/Nested"),
            ("drawings", "CSA Drawings/1001/Notes"),
            ("drawings", "3D Scans/Springs/One"));
        Assert.Equal("new", dry.GetProperty("results")[0].GetProperty("action").GetString());
        Assert.Equal("skipped", dry.GetProperty("results")[1].GetProperty("action").GetString());
        Assert.Equal("new", dry.GetProperty("results")[2].GetProperty("action").GetString());
        Assert.Equal("skipped", dry.GetProperty("results")[3].GetProperty("action").GetString());
        Assert.Equal(0, Db(db => db.Folders.Count(f => f.Name == "Empty" || f.Name == "Nested")));
        Assert.Equal(0, Db(db => db.DrawingFolders.Count(f => f.Name == "Notes" || f.Name == "Springs" || f.Name == "One")));

        var madeFolders = await Folders(sync, dryRun: false,
            ("files", "Quality Assurance Documentation/Empty/Nested"),
            ("files", "CTW Automation/Empty/Nested"),
            ("files", "Suspension Calculator/OLD Versions"),
            ("files", "Not A Real Folder/Empty"),
            ("files", "Part drawings/Empty"),
            ("files", "ISO Compliance Documents/02_Procedures/TST _Work_Instructions/EmptyBatch"),
            ("files", "ISO Compliance Documents/02_Procedures/TST _Work_Instructions/EmptyBatch/~$Temp"),
            ("drawings", "CSA Drawings/1001/Notes"),
            ("drawings", "3D Scans/Springs/One"),
            ("drawings", "Fuel Pump Drawings/NAPA/SkipMe"));
        var results = madeFolders.GetProperty("results");
        Assert.Equal("skipped", results[0].GetProperty("action").GetString());
        Assert.Contains("not created on its own", results[0].GetProperty("message").GetString());
        Assert.Equal("skipped", results[1].GetProperty("action").GetString());
        Assert.Contains("CTW Automation", results[1].GetProperty("message").GetString());
        Assert.Equal("skipped", results[2].GetProperty("action").GetString());
        Assert.Contains("Suspension Calculator", results[2].GetProperty("message").GetString());
        Assert.Equal("skipped", results[3].GetProperty("action").GetString());
        Assert.Contains("Not A Real Folder", results[3].GetProperty("message").GetString());
        Assert.Equal("skipped", results[4].GetProperty("action").GetString());
        Assert.Equal("skipped", results[5].GetProperty("action").GetString());
        Assert.Equal("skipped", results[6].GetProperty("action").GetString());
        Assert.Equal("skipped", results[7].GetProperty("action").GetString());
        Assert.Equal("skipped", results[8].GetProperty("action").GetString());
        Assert.Equal("skipped", results[9].GetProperty("action").GetString());

        Assert.Equal("ctw automation", Db(db => db.Folders.Single(f => f.ParentId == null && f.NameKey == "ctw automation").Name));
        Assert.Equal("Templates", Db(db => db.Folders.Single(f => f.NameKey == "templates").Name));
        Assert.Equal(0, Db(db => db.Folders.Count(f => f.NameKey == "quality assurance documentation" || f.NameKey == "empty" || f.NameKey == "nested" || f.NameKey == "suspension calculator" || f.NameKey == "not a real folder" || f.NameKey == "part drawings")));
        Assert.Equal(0, Db(db => db.WorkInstructionFolders.Count()));
        Assert.Equal(0, Db(db => db.WorkInstructions.Count()));
        Assert.Equal("CSA Drawings", Db(db => db.DrawingFolders.Single(f => f.ParentId == null).Name));
        Assert.Equal(0, Db(db => db.DrawingFolders.Count(f => f.NameKey == "1001" || f.NameKey == "notes" || f.NameKey == "3d scans" || f.NameKey == "napa")));
        Assert.Equal(0, Db(db => db.Drawings.Count()));

        Assert.Equal("added", (await Upload(sync, "files", "Quality Assurance Documentation/Empty/Nested/Spec.pdf", Text("spec"), DateTime.UtcNow)).GetProperty("outcome").GetString());
        Assert.Equal("Quality Assurance Documentation", Db(db => db.Folders.Single(f => f.ParentId == null && f.NameKey == "quality assurance documentation").Name));
        Assert.Equal("Empty", Db(db => db.Folders.Single(f => f.NameKey == "empty").Name));
        Assert.Equal("Nested", Db(db => db.Folders.Single(f => f.NameKey == "nested").Name));
        Assert.Equal("added", (await Upload(sync, "files", "ISO Compliance Documents/02_Procedures/TST _Work_Instructions/EmptyBatch/WIN-1.docx", Text("wi"), DateTime.UtcNow)).GetProperty("outcome").GetString());
        Assert.Equal("EmptyBatch", Db(db => db.WorkInstructionFolders.Single(f => f.NameKey == "emptybatch").Name));
        Assert.Equal("TST _Work_Instructions", Db(db => db.WorkInstructionFolders.Single(f => f.ParentId == null && f.NameKey == "tst _work_instructions").Name));
        Assert.Equal("added", (await Upload(sync, "drawings", "CSA Drawings/1001/Notes/1009.pdf", Text("%PDF 1009"), DateTime.UtcNow)).GetProperty("outcome").GetString());
        Assert.Equal("1001", Db(db => db.DrawingFolders.Single(f => f.NameKey == "1001").Name));
        Assert.Equal("Notes", Db(db => db.DrawingFolders.Single(f => f.NameKey == "notes").Name));
        Assert.Equal("1009.pdf", Db(db => db.Drawings.Include(d => d.Revisions).Single().Revisions.Single().FileName));

        var again = await Folders(sync, dryRun: false, ("files", "quality assurance documentation/empty/nested"), ("drawings", "csa drawings/1001/notes"));
        Assert.Equal("unchanged", again.GetProperty("results")[0].GetProperty("action").GetString());
        Assert.Equal("unchanged", again.GetProperty("results")[1].GetProperty("action").GetString());
        Assert.Equal("ctw automation", Db(db => db.Folders.Single(f => f.ParentId == null && f.NameKey == "ctw automation").Name));
        Assert.Equal("Quality Assurance Documentation", Db(db => db.Folders.Single(f => f.ParentId == null && f.NameKey == "quality assurance documentation").Name));
        Assert.Equal("CSA Drawings", Db(db => db.DrawingFolders.Single(f => f.ParentId == null).Name));
    }

    [Fact]
    public async Task Excluded_files_and_folders_are_refused_and_drawing_pdfs_are_not_renamed()
    {
        var (admin, sync) = await SetupAsync();
        var when = DateTime.UtcNow;
        var bytes = Text("bytes");

        async Task<string> Skipped(string target, string path)
        {
            var up = await Upload(sync, target, path, bytes, when);
            Assert.Equal("skipped", up.GetProperty("outcome").GetString());
            return up.GetProperty("message").GetString()!;
        }

        Assert.Contains("Pictures", await Skipped("files", "j project/shot.png"));
        Assert.Contains("Pictures", await Skipped("files", "SENSEN Shock Development Pictures/Second Batch/a.webp"));
        Assert.Contains("Packed archives", await Skipped("files", "SENSEN Shock Development Pictures/Second Batch.zip"));
        Assert.Contains("Videos", await Skipped("files", "incoming inspection/clip.mp4"));
        Assert.Contains("Backup", await Skipped("files", "j project/Organize.bat"));
        Assert.Contains("Backup", await Skipped("drawings", "CSA Drawings/1001/1001.bak"));
        Assert.Contains("CAD", await Skipped("drawings", "CSA Drawings/1004/1004.dwg"));
        Assert.Contains("CAD", await Skipped("files", "Development documents/model.step"));
        Assert.Contains("Program", await Skipped("files", "Probe/Probe.exe"));
        Assert.Contains("Program", await Skipped("files", "Probe/Probe.dll"));
        Assert.Contains("Program", await Skipped("files", "Probe/app.config"));
        Assert.Contains("Program", await Skipped("files", "Probe/Drivers/FTDI Serial Drivers/licence.txt"));
        Assert.Contains("Program", await Skipped("files", "Probe/settings.xml"));
        Assert.Contains("Program", await Skipped("files", "Probe/Probe.exe.WebView2/EBWebView/PlaceHolder.json"));
        Assert.Contains("CTW Automation", await Skipped("files", "CTW Automation/Settings/Probe.xml"));
        Assert.Contains("Suspension Calculator", await Skipped("files", "Suspension Calculator/Suspension_Calculator_Web_v2.9.html"));
        Assert.Contains("3D Scans", await Skipped("drawings", "3D Scans/Springs/SP08509/scan.stl"));
        Assert.Contains("Only PDF", await Skipped("drawings", "CSA Drawings/notes/Sheet.xlsx"));
        Assert.Contains("OLD drawing", await Skipped("drawings", "Fuel Pump Drawings/All/JH-A331/JH-A331 OLD.pdf"));
        Assert.Contains("OLD drawing", await Skipped("drawings", "Fuel Pump Drawings/All/JH-A331/JH-A331 OLD 2.pdf"));
        // An OLD file in the File Room is a document, not a drawing backup, so it is still copied.
        Assert.Equal("new", (await Check(sync, "files", "Development documents/S0039-806 OLD.pdf", bytes, when)).GetProperty("action").GetString());
        Assert.Equal("new", (await Check(sync, "files", "Probe/Notes.pdf", bytes, when)).GetProperty("action").GetString());
        Assert.Equal(0, Db(db => db.Files.Count() + db.Drawings.Count()));
        Assert.Equal(0, Db(db => db.Folders.Count(f => f.NameKey == "ctw automation" || f.NameKey == "suspension calculator" || f.NameKey == "3d scans")));
        Assert.Equal(0, Db(db => db.DrawingFolders.Count(f => f.NameKey == "3d scans")));

        var list = Text("kept in the app");
        var listPath = "ISO Compliance Documents/01_Quality_Manual/LST-EQP-001 - Master Equipment List - Rev B.xlsx";
        var form = new MultipartFormDataContent
        {
            { new StringContent("new"), "mode" }, { new ByteArrayContent(list), "files", "LST-EQP-001 - Master Equipment List - Rev B.xlsx" },
            { new StringContent(listPath), "paths" },
        };
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync("/api/files/upload", form)).StatusCode);
        var refused = await Upload(sync, "files", listPath, Text("newer from the X drive"), DateTime.UtcNow.AddMinutes(10));
        Assert.Equal("skipped", refused.GetProperty("outcome").GetString());
        Assert.Contains("LST-EQP-001", refused.GetProperty("message").GetString());
        var kept = Db(db => db.Files.Single(f => f.Name.StartsWith("LST-EQP-001")));
        Assert.Equal(1, kept.CurrentVersion);
        Assert.Equal(list.Length, kept.Size);

        var pdf = Text("%PDF twin");
        var clean = "Fuel Pump Drawings/All/JH-A171B/JH-A171B.pdf";
        var copy = "Fuel Pump Drawings/All/JH-A171B/JH-A171B.pdf\u200c";
        var check = await sync.PostAsJsonAsync("/api/xdrive/check", new
        {
            runId = Guid.NewGuid(), kind = "scan", computer = "TEST-PC", dryRun = true,
            items = new[]
            {
                new { target = "drawings", path = clean, size = pdf.LongLength, modified = when, sha256 = Sha(pdf) },
                new { target = "drawings", path = copy, size = pdf.LongLength, modified = when, sha256 = Sha(pdf) },
            },
        });
        Assert.Equal(HttpStatusCode.OK, check.StatusCode);
        var pair = (await Json(check)).GetProperty("results");
        Assert.Equal("new", pair[0].GetProperty("action").GetString());
        Assert.Equal("skipped", pair[1].GetProperty("action").GetString());
        Assert.Contains("invisible", pair[1].GetProperty("message").GetString());

        Assert.Equal("added", (await Upload(sync, "drawings", clean, pdf, when)).GetProperty("outcome").GetString());
        var second = await Upload(sync, "drawings", copy, pdf, when, Guid.NewGuid());
        Assert.Equal("skipped", second.GetProperty("outcome").GetString());
        Assert.Contains("invisible", second.GetProperty("message").GetString());
        var drawing = Db(db => db.Drawings.Include(x => x.Revisions).Single(x => x.DrawingNumber == "JH-A171B"));
        Assert.Equal("JH-A171B.pdf", drawing.Revisions.Single().FileName);

        var batchRun = Guid.NewGuid();
        var laterClean = "Fuel Pump Drawings/All/JH-A344/JH-A344.pdf";
        var laterCopy = "Fuel Pump Drawings/All/JH-A344/JH-A344.pdf\u200c";
        Assert.Equal("new", (await Check(sync, "drawings", laterClean, pdf, when, runId: batchRun)).GetProperty("action").GetString());
        var later = await Check(sync, "drawings", laterCopy, pdf, when, runId: batchRun);
        Assert.Equal("skipped", later.GetProperty("action").GetString());
        var laterUp = await Upload(sync, "drawings", laterCopy, pdf, when, batchRun);
        Assert.Equal("skipped", laterUp.GetProperty("outcome").GetString());
        Assert.Equal(0, Db(db => db.Drawings.Count(d => d.DrawingNumber == "JH-A344")));

        var only = "Fuel Pump Drawings/All/JH-A328/JH-A328.pdf\u200c\u200c";
        Assert.Equal("added", (await Upload(sync, "drawings", only, pdf, when)).GetProperty("outcome").GetString());
        var keptName = Db(db => db.Drawings.Include(x => x.Revisions).Single(x => x.DrawingNumber == "JH-A328").Revisions.Single());
        Assert.Equal("JH-A328.pdf\u200c\u200c", keptName.FileName);
        Assert.Equal("application/pdf", keptName.ContentType);
        Assert.Equal(2, Db(db => db.Drawings.Count()));
    }
}
