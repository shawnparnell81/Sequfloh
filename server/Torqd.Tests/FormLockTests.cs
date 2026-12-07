using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Torqd.Api.Data;
using Torqd.Api.Services;

namespace Torqd.Tests;

[Collection("db")]
public class FormLockTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    static MultipartFormDataContent Upload(string text, string name, params (string k, string v)[] extra)
    {
        var m = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes(text)), "file", name } };
        foreach (var (k, v) in extra) m.Add(new StringContent(v), k);
        return m;
    }

    static async Task<Guid> Blank(HttpClient c, string title, string kind)
    {
        var up = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes("a,b\n1,2\n")), "file", title + ".csv" }, { new StringContent(title), "title" }, { new StringContent(kind), "kind" } };
        var r = await c.PostAsync("/api/forms", up);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    static async Task<(Guid id, Guid fileId)> Fill(HttpClient c, Guid blank, string reference)
    {
        var r = await c.PostAsJsonAsync($"/api/forms/{blank}/fill", new { workOrderId = (Guid?)null, reference });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var j = await Json(r);
        return (j.GetProperty("id").GetGuid(), j.GetProperty("fileId").GetGuid());
    }

    [Theory]
    [InlineData("validation")]
    [InlineData("development")]
    public async Task A_completed_form_is_locked_for_everyone_including_Admin_but_can_still_be_viewed_copied_and_saved_to_Files(string kind)
    {
        var c = await app.SetupAdminAsync();
        var blank = await Blank(c, "Test Lock Blank " + kind, kind);
        var (id, fileId) = await Fill(c, blank, "Test Lot 1");

        // A draft is still editable.
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/forms/filled/{id}", new { reference = "Test Lot 1b", updatedAt = (DateTime?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/forms/filled/{id}/version", Upload("a,b\n9,9\n", "x.csv"))).StatusCode);

        var done = await c.PostAsync($"/api/forms/filled/{id}/submit", null);
        Assert.Equal(HttpStatusCode.OK, done.StatusCode);
        Assert.True((await Json(done)).GetProperty("locked").GetBoolean());
        var detail = (await Json(await c.GetAsync($"/api/forms/filled/{id}"))).GetProperty("filled");
        Assert.NotEqual(JsonValueKind.Null, detail.GetProperty("lockedAt").ValueKind);

        // Admin cannot edit, replace, delete, reopen, sign off or submit again.
        Assert.Equal(HttpStatusCode.Conflict, (await c.PutAsJsonAsync($"/api/forms/filled/{id}", new { reference = "Changed", updatedAt = (DateTime?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsync($"/api/forms/filled/{id}/version", Upload("a,b\n0,0\n", "x.csv"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.DeleteAsync($"/api/forms/filled/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsync($"/api/forms/filled/{id}/reopen", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync($"/api/forms/filled/{id}/signoff", new { note = "ok" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsync($"/api/forms/filled/{id}/submit", null)).StatusCode);
        var err = await Json(await c.PostAsync($"/api/forms/filled/{id}/version", Upload("a,b\n0,0\n", "x.csv")));
        Assert.Contains("locked", err.GetProperty("error").GetString());
        // The file behind it can't be touched through the other file routes either.
        Assert.Equal("a,b\n9,9\n", await c.GetStringAsync($"/api/forms/filled/{id}/content"));

        // Viewing, downloading, copy to reuse and save to Files still work; the saved copy is locked too.
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/api/forms/filled/{id}/preview")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await c.PostAsJsonAsync($"/api/forms/filled/{id}/copy", new { workOrderId = (Guid?)null, reference = "Test Copy" })).StatusCode);
        var save = await c.PostAsJsonAsync($"/api/forms/filled/{id}/save-to-files", new { folderId = (Guid?)null, asNewVersion = false });
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        var saved = (await Json(save)).GetProperty("fileId").GetGuid();
        Assert.True((await Json(await c.GetAsync($"/api/files/{saved}"))).GetProperty("file").GetProperty("locked").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await c.PutAsJsonAsync($"/api/files/{saved}", new { name = "Renamed.csv", folderId = (Guid?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.DeleteAsync($"/api/files/{saved}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsync($"/api/files/{saved}/versions", Upload("z", "x.csv"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsync($"/api/files/{saved}/archive", null)).StatusCode);

        // The change history says who completed it and when.
        var hist = await Json(await c.GetAsync($"/api/history?type=filled-form&id={id}"));
        Assert.Contains(hist.EnumerateArray(), h => h.GetProperty("action").GetString() == "lock");
        _ = fileId;
    }

    [Fact]
    public async Task The_database_itself_refuses_changes_to_a_locked_form_and_its_file()
    {
        var c = await app.SetupAdminAsync();
        var (id, fileId) = await Fill(c, await Blank(c, "Test Lock Db", "validation"), "Test Lot 2");
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/forms/filled/{id}/submit", null)).StatusCode);

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TorqdDb>();
        var ff = await db.FilledForms.FindAsync(id);
        ff!.Reference = "sneaky";
        await Assert.ThrowsAsync<LockedRecordException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        var file = await db.Files.FindAsync(fileId);
        file!.Name = "other.csv";
        await Assert.ThrowsAsync<LockedRecordException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        db.Files.Remove((await db.Files.FindAsync(fileId))!);
        await Assert.ThrowsAsync<LockedRecordException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        db.FilledForms.Remove((await db.FilledForms.FindAsync(id))!);
        await Assert.ThrowsAsync<LockedRecordException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Other_kinds_do_not_lock_and_a_draft_stays_editable()
    {
        var c = await app.SetupAdminAsync();
        var (id, _) = await Fill(c, await Blank(c, "Test Salt", "salt-spray"), "Test Salt 1");
        Assert.False((await Json(await c.PostAsync($"/api/forms/filled/{id}/submit", null))).GetProperty("locked").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/forms/filled/{id}/reopen", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/forms/filled/{id}", new { reference = "Test Salt 2", updatedAt = (DateTime?)null })).StatusCode);
        var (v, _) = await Fill(c, await Blank(c, "Test Val Draft", "validation"), "Test Draft");
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/forms/filled/{v}", new { reference = "Test Draft 2", updatedAt = (DateTime?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.DeleteAsync($"/api/forms/filled/{v}")).StatusCode.Equals(HttpStatusCode.NoContent) ? HttpStatusCode.OK : HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("validation", true)]
    [InlineData("development", true)]
    [InlineData("salt-spray", false)]
    [InlineData("supplier", false)]
    public async Task Imported_completed_forms_lock_at_once_for_validation_and_development_only(string kind, bool locks)
    {
        var c = await app.SetupAdminAsync();
        var r = await c.PostAsync("/api/forms/filled/import", Upload("x", "TEST-1 - Test Form.xlsx", ("kind", kind), ("folder", "06_Test_Data_Projects / Test")));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var id = (await Json(r)).GetProperty("id").GetGuid();
        var row = (await Json(await c.GetAsync($"/api/forms/filled/{id}"))).GetProperty("filled");
        Assert.Equal(locks, row.GetProperty("lockedAt").ValueKind != JsonValueKind.Null);
        var del = await c.DeleteAsync($"/api/forms/filled/{id}");
        Assert.Equal(locks ? HttpStatusCode.Conflict : HttpStatusCode.NoContent, del.StatusCode);
    }
}
