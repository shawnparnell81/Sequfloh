using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Torqd.Api.Forms.Built;

namespace Torqd.Tests;

[Collection("db")]
public class BuiltFormLibraryTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => JsonSerializer.Deserialize<JsonElement>(await r.Content.ReadAsStringAsync());

    [Fact]
    public void All_284_templates_load_and_NCR_complaint_and_audit_templates_are_hidden_but_repair_and_rework_stay()
    {
        Assert.Equal(284, TemplateLibrary.Templates.Count);
        var hidden = TemplateLibrary.Templates.Where(HiddenTemplates.IsHidden).ToList();
        Assert.All(TemplateLibrary.Templates.Where(t => t.Category == "AUDIT"), t => Assert.True(HiddenTemplates.IsHidden(t), t.Title));
        var kept = TemplateLibrary.Templates.Where(t => System.Text.RegularExpressions.Regex.IsMatch(t.Title, @"(?i)^\s*(repair|rework) authorization\b")).ToList();
        Assert.NotEmpty(kept);
        Assert.All(kept, t => Assert.False(HiddenTemplates.IsHidden(t), t.Title));
        Assert.DoesNotContain(HiddenTemplates.Listed, t => System.Text.RegularExpressions.Regex.IsMatch(t.Title, @"(?i)\bcomplaints?\b"));
        Assert.InRange(hidden.Count, 30, 60);
    }

    [Fact]
    public async Task The_library_lists_only_shown_templates_and_starting_from_one_makes_a_blank_draft_copy()
    {
        var c = await app.SetupAdminAsync();
        var lib = await Json(await c.GetAsync("/api/forms/built/library"));
        var templates = lib.GetProperty("templates").EnumerateArray().ToList();
        Assert.Equal(HiddenTemplates.Listed.Count(), templates.Count);
        Assert.DoesNotContain(lib.GetProperty("categories").EnumerateArray(), x => x.GetProperty("code").GetString() == "AUDIT");
        var key = templates.First(t => t.GetProperty("category").GetString() == "INSPECTION").GetProperty("key").GetString()!;
        var one = await Json(await c.GetAsync($"/api/forms/built/library/{key}"));
        Assert.True(one.GetProperty("definition").GetProperty("sections").GetArrayLength() > 0);

        var made = await c.PostAsJsonAsync("/api/forms/built", new { title = "Library copy " + Guid.NewGuid().ToString("N")[..6], libraryKey = key });
        Assert.Equal(HttpStatusCode.Created, made.StatusCode);
        var id = (await Json(made)).GetProperty("id").GetGuid();
        var d = await Json(await c.GetAsync($"/api/forms/built/{id}"));
        Assert.Equal("Draft", d.GetProperty("design").GetProperty("status").GetString());
        Assert.Equal(key, d.GetProperty("design").GetProperty("libraryKey").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/forms/built", new { title = "Nope " + Guid.NewGuid(), libraryKey = "no-such-template" })).StatusCode);
    }

    [Fact]
    public async Task An_Excel_form_converts_to_a_draft_with_its_labels_and_tables_and_no_values()
    {
        var c = await app.SetupAdminAsync();
        using var ms = new MemoryStream();
        using (var wb = new XLWorkbook())
        {
            var ws = wb.AddWorksheet("Receiving");
            ws.Cell(1, 1).Value = "Part Number:"; ws.Cell(1, 2).Value = "ABC-123";
            ws.Cell(2, 1).Value = "Inspection Date";
            ws.Cell(4, 1).Value = "Characteristic"; ws.Cell(4, 2).Value = "Result"; ws.Cell(4, 3).Value = "Inspector";
            ws.Cell(5, 1).Value = "Visual"; ws.Cell(6, 1).Value = "Dimensional";
            wb.SaveAs(ms);
        }
        ms.Position = 0;
        var form = new MultipartFormDataContent { { new StreamContent(ms), "file", "Receiving Check.xlsx" }, { new StringContent("Receiving check " + Guid.NewGuid().ToString("N")[..6]), "title" } };
        var r = await c.PostAsync("/api/forms/built/import-excel", form);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var id = (await Json(r)).GetProperty("id").GetGuid();
        var d = await Json(await c.GetAsync($"/api/forms/built/{id}"));
        var def = d.GetProperty("definition");
        var fields = def.GetProperty("fields").EnumerateArray().ToList();
        Assert.Contains(fields, f => f.GetProperty("label").GetString() == "Part Number");
        Assert.Contains(fields, f => f.GetProperty("label").GetString() == "Inspection Date" && f.GetProperty("type").GetString() == "date");
        Assert.DoesNotContain(fields, f => f.GetProperty("label").GetString() == "ABC-123");
        var t = def.GetProperty("tables")[0];
        Assert.Equal(new[] { "Visual", "Dimensional" }, t.GetProperty("fixedRows").EnumerateArray().Select(x => x.GetString()).ToArray());
        Assert.Equal(new[] { "Result", "Inspector" }, t.GetProperty("columns").EnumerateArray().Select(x => x.GetProperty("label").GetString()).ToArray());
    }
}
