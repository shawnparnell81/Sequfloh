using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Torqd.Api.Data;

namespace Torqd.Tests;

[Collection("db")]
public class FilledImportTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task Test_data_project_files_are_copied_into_their_filled_forms_section_once_and_the_file_room_is_untouched()
    {
        var c = await app.SetupAdminAsync();
        var iso = (await Json(await c.PostAsJsonAsync("/api/files/folders", new { parentId = (Guid?)null, name = "ISO Compliance documents" }))).GetProperty("id").GetGuid();
        string[] paths =
        [
            "06_Test_Data_Projects/LST-DEV-001 - Test Development Log.xlsx",
            "06_Test_Data_Projects/Validation Documents/Test CSA Validation/VAL-TEST-1 - Test FPI .xlsx",
            "06_Test_Data_Projects/Validation Documents/Test CSA Validation/~$VAL-TEST-1 - Test FPI .xlsx",
            "06_Test_Data_Projects/Development_Documents/Test Shock Development/TRP-TEST-1 - Test Dev.xlsx",
            "06_Test_Data_Projects/Development_Documents/Test Shock Development/test pics.jpg",
            "06_Test_Data_Projects/Development_Documents/Legacy/Test Vendor/TRP-TEST-1 - Test Dev.xlsx",
            "06_Test_Data_Projects/Development_Documents/Legacy/Test Vendor/test reports.rar",
            "06_Test_Data_Projects/Salt_Spray_Test Reports/TRP-TEST-2 - Test Salt Spray.xlsx",
            "06_Test_Data_Projects/Supplier_Comparisions/TRP-TEST-3 - Test Benchmark.pdf",
            "06_Test_Data_Projects/Calibrations Calculator Test Reports/TRP-TEST-4 - Test Calibration.xlsx",
        ];
        var form = new MultipartFormDataContent { { new StringContent(iso.ToString()), "folderId" }, { new StringContent("new"), "mode" } };
        foreach (var p in paths) { form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("test " + p)), "files", Path.GetFileName(p)); form.Add(new StringContent(p), "paths"); }
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync("/api/files/upload", form)).StatusCode);

        Assert.Equal(0, await Torqd.Api.Forms.FilledImport.RunAsync(app.Services, dryRun: true, authorEmail: "test.admin@example.test"));
        Assert.Equal(0, (await Json(await c.GetAsync("/api/forms/filled"))).GetArrayLength());

        Assert.Equal(0, await Torqd.Api.Forms.FilledImport.RunAsync(app.Services, dryRun: false, authorEmail: "test.admin@example.test"));
        string[] Names(JsonElement e) => e.EnumerateArray().Select(x => x.GetProperty("fileName").GetString()!).Order().ToArray();
        var val = await Json(await c.GetAsync("/api/forms/filled?kind=validation"));
        Assert.Equal(["VAL-TEST-1 - Test FPI .xlsx"], Names(val));
        Assert.Equal("06_Test_Data_Projects / Validation Documents / Test CSA Validation", val[0].GetProperty("reference").GetString());
        Assert.Equal(["LST-DEV-001 - Test Development Log.xlsx", "TRP-TEST-1 - Test Dev.xlsx", "TRP-TEST-1 - Test Dev.xlsx"], Names(await Json(await c.GetAsync("/api/forms/filled?kind=development"))));
        Assert.Equal(["TRP-TEST-2 - Test Salt Spray.xlsx"], Names(await Json(await c.GetAsync("/api/forms/filled?kind=salt-spray"))));
        Assert.Equal(["TRP-TEST-3 - Test Benchmark.pdf"], Names(await Json(await c.GetAsync("/api/forms/filled?kind=supplier"))));
        Assert.Equal(6, (await Json(await c.GetAsync("/api/forms/filled"))).GetArrayLength());

        // Run again: nothing new. The File Room still has all ten files, and the placeholders stay out of the Blank Forms list.
        Assert.Equal(0, await Torqd.Api.Forms.FilledImport.RunAsync(app.Services, dryRun: false, authorEmail: "test.admin@example.test"));
        Assert.Equal(6, (await Json(await c.GetAsync("/api/forms/filled"))).GetArrayLength());
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TorqdDb>();
        Assert.Equal(10, await db.Files.CountAsync(f => f.Scope == "files"));
        Assert.Equal(0, (await Json(await c.GetAsync("/api/forms"))).GetArrayLength());
        Assert.Equal(4, await db.FormTemplates.CountAsync(t => t.IsRetired && t.Title.StartsWith("Imported – ")));
    }

    [Fact]
    public async Task Filled_forms_list_returns_every_row_past_two_thousand()
    {
        var c = await app.SetupAdminAsync();
        var up = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes("a")), "file", "Test Blank.csv" }, { new StringContent("Test Blank"), "title" }, { new StringContent("development"), "kind" } };
        var tid = (await Json(await c.PostAsync("/api/forms", up))).GetProperty("id").GetGuid();
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TorqdDb>();
            for (var i = 0; i < 2005; i++)
            {
                var ff = new Torqd.Api.Domain.FilledForm { TemplateId = tid, TemplateVersion = 1, Reference = $"Test {i}" };
                var file = new Torqd.Api.Domain.StoredFile { Scope = "filled", OwnerId = ff.Id, Name = $"Test {i}.csv", NameKey = $"test {i}.csv", CurrentVersion = 1 };
                ff.FileId = file.Id;
                db.Files.Add(file); db.FilledForms.Add(ff);
            }
            await db.SaveChangesAsync();
        }
        Assert.Equal(2005, (await Json(await c.GetAsync("/api/forms/filled"))).GetArrayLength());
        Assert.Equal(2005, (await Json(await c.GetAsync("/api/forms/filled?kind=development"))).GetArrayLength());
    }
}
