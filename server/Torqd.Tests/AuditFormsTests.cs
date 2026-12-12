using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Torqd.Api.Forms.Built;

namespace Torqd.Tests;

/// <summary>The ISO 9001:2026 audit checklist, schedule and report: installed from the library, released, filled in the app.</summary>
[Collection("db")]
public class AuditFormsTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;
    static async Task<JsonElement> Json(HttpResponseMessage r) => JsonSerializer.Deserialize<JsonElement>(await r.Content.ReadAsStringAsync());

    [Fact]
    public void Checklist_covers_every_iso_9001_2026_clause_and_the_2026_changes()
    {
        var t = TemplateLibrary.Find("iso9001-2026-audit-checklist")!;
        var rows = t.Definition.Tables.SelectMany(x => x.FixedRows ?? []).ToList();
        Assert.True(rows.Count >= 140);
        foreach (var clause in new[] { "4.1", "4.2", "4.3", "4.4", "5.1.1", "5.1.2", "5.2.1", "5.2.2", "5.3", "6.1.1", "6.1.2", "6.1.3", "6.2.1", "6.2.2", "6.3",
            "7.1.1", "7.1.2", "7.1.3", "7.1.4", "7.1.5.1", "7.1.5.2", "7.1.6", "7.2", "7.3", "7.4", "7.5.1", "7.5.2", "7.5.3.1", "7.5.3.2",
            "8.1", "8.2.1", "8.2.2", "8.2.3.1", "8.2.3.2", "8.2.4", "8.3.1", "8.3.2", "8.3.3", "8.3.4", "8.3.5", "8.3.6", "8.4.1", "8.4.2", "8.4.3",
            "8.5.1", "8.5.2", "8.5.3", "8.5.4", "8.5.5", "8.5.6", "8.6", "8.7.1", "8.7.2", "9.1.1", "9.1.2", "9.1.3", "9.2.1", "9.2.2", "9.3.1", "9.3.2", "9.3.3",
            "10.1", "10.2.1", "10.2.2" })
            Assert.Contains(rows, r => r.StartsWith(clause + " |"));
        // 2026 edition: 10.3 is merged into 10.1, so there is no 10.3 question.
        Assert.DoesNotContain(rows, r => r.StartsWith("10.3 "));
        Assert.Contains(rows, r => r.StartsWith("5.1.1") && r.Contains("quality culture"));
        Assert.Contains(rows, r => r.StartsWith("4.1") && r.Contains("climate change"));
        Assert.True(rows.Count(r => r.Contains("[2026]")) >= 15);
        Assert.Contains(rows, r => r.StartsWith("IATF 8.5.1.1"));
    }

    [Fact]
    public async Task Audit_forms_install_release_and_fill_in_the_app_with_calculations()
    {
        var c = await app.SetupAdminAsync();
        var lib = await Json(await c.GetAsync("/api/forms/built/library"));
        var keys = lib.GetProperty("templates").EnumerateArray().Select(x => x.GetProperty("key").GetString()).ToHashSet();
        Assert.Contains("iso9001-2026-audit-checklist", keys);
        Assert.Contains("iso9001-2026-audit-schedule", keys);
        Assert.Contains("iso9001-2026-audit-report", keys);

        async Task<Guid> Install(string key, string title)
        {
            // No form number yet: the person releasing types it later.
            var r = await c.PostAsJsonAsync("/api/forms/built", new { title, libraryKey = key, category = "Audits" });
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);
            return (await Json(r)).GetProperty("id").GetGuid();
        }
        var checklist = await Install("iso9001-2026-audit-checklist", "Test Internal Audit Checklist");
        var schedule = await Install("iso9001-2026-audit-schedule", "Test Internal Audit Schedule");
        var report = await Install("iso9001-2026-audit-report", "Test Internal Audit Report");

        // Release follows the format rules: a Document ID is required at release.
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"/api/forms/built/{checklist}/release", new { rev = "A", changeDescription = "Initial release", password = "test-password-1" })).StatusCode);
        await c.PutAsJsonAsync($"/api/forms/built/{checklist}", new { title = "Test Internal Audit Checklist", documentId = "FRM-GEN-901", category = "Audits" });
        var rel = await c.PostAsJsonAsync($"/api/forms/built/{checklist}/release", new { rev = "A", changeDescription = "Initial release", password = "test-password-1" });
        Assert.True(rel.StatusCode == HttpStatusCode.OK, await rel.Content.ReadAsStringAsync());

        // Fill the checklist in the app: grade some questions and see the score.
        var eid = (await Json(await c.PostAsJsonAsync($"/api/forms/built/{checklist}/entries", new { reference = "Test audit" }))).GetProperty("id").GetGuid();
        var c4 = TemplateLibrary.Find("iso9001-2026-audit-checklist")!.Definition.Tables.First(t => t.Key == "ck_c4");
        var rows = c4.FixedRows!.Select((_, i) => new Dictionary<string, string?> { ["c4_result"] = i switch { 0 => "Major nonconformity", 1 => "Minor nonconformity", 2 => "Not applicable", _ => "Conforms" }, ["c4_evidence"] = "Test evidence" }).ToList();
        var saved = await c.PutAsJsonAsync($"/api/forms/built/entries/{eid}", new { values = new Dictionary<string, string?> { ["ck_iatf"] = "No", ["ck_c4"] = JsonSerializer.Serialize(rows) }, reference = "Test audit" });
        Assert.True(saved.StatusCode == HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        var v = (await Json(saved)).GetProperty("values");
        var graded = c4.FixedRows!.Count - 1;          // the N/A row is left out
        Assert.Equal(graded.ToString(), v.GetProperty("ck_graded").GetString());
        Assert.Equal("1", v.GetProperty("ck_major").GetString());
        Assert.Equal("1", v.GetProperty("ck_minor").GetString());
        var expected = Math.Round((decimal)((graded - 2) * 2 + 1) / (graded * 2) * 100, 0);
        Assert.Equal(expected.ToString(System.Globalization.CultureInfo.InvariantCulture), v.GetProperty("ck_pct").GetString());
        Assert.Equal("Not conforming: major nonconformity", v.GetProperty("ck_verdict").GetString());

        // The schedule counts planned and completed audits per process and flags processes below their required frequency.
        await c.PutAsJsonAsync($"/api/forms/built/{schedule}", new { title = "Test Internal Audit Schedule", documentId = "FRM-GEN-902", category = "Audits" });
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/forms/built/{schedule}/release", new { rev = "A", changeDescription = "Initial release", password = "test-password-1" })).StatusCode);
        var sid = (await Json(await c.PostAsJsonAsync($"/api/forms/built/{schedule}/entries", new { reference = "2027" }))).GetProperty("id").GetGuid();
        var sched = new List<Dictionary<string, string?>>
        {
            new() { ["sr_risk"] = "High", ["sr_freq"] = "2", ["sr_mar"] = "C", ["sr_sep"] = "P" },
            new() { ["sr_risk"] = "High", ["sr_freq"] = "2", ["sr_jun"] = "P" },
        };
        var sv = (await Json(await c.PutAsJsonAsync($"/api/forms/built/entries/{sid}", new { values = new Dictionary<string, string?> { ["sch_rows"] = JsonSerializer.Serialize(sched) }, reference = "2027" }))).GetProperty("values");
        Assert.Equal("3", sv.GetProperty("sch_planned_total").GetString());
        Assert.Equal("1", sv.GetProperty("sch_done_total").GetString());
        Assert.Equal("1", sv.GetProperty("sch_short_total").GetString());

        // The report tallies findings and calls for a follow-up when there is a major.
        await c.PutAsJsonAsync($"/api/forms/built/{report}", new { title = "Test Internal Audit Report", documentId = "FRM-GEN-903", category = "Audits" });
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/forms/built/{report}/release", new { rev = "A", changeDescription = "Initial release", password = "test-password-1" })).StatusCode);
        var rid = (await Json(await c.PostAsJsonAsync($"/api/forms/built/{report}/entries", new { reference = "Test audit" }))).GetProperty("id").GetGuid();
        var findings = new[]
        {
            new Dictionary<string, string?> { ["rf_no"] = "1", ["rf_grade"] = "Major nonconformity", ["rf_clause"] = "8.7.1", ["rf_requirement"] = "Test", ["rf_statement"] = "Test", ["rf_status"] = "Open" },
            new Dictionary<string, string?> { ["rf_no"] = "2", ["rf_grade"] = "Opportunity for improvement", ["rf_clause"] = "7.1.6", ["rf_requirement"] = "Test", ["rf_statement"] = "Test", ["rf_status"] = "Closed" },
        };
        var rv = (await Json(await c.PutAsJsonAsync($"/api/forms/built/entries/{rid}", new { values = new Dictionary<string, string?> { ["rp_finding_rows"] = JsonSerializer.Serialize(findings) }, reference = "Test audit" }))).GetProperty("values");
        Assert.Equal("1", rv.GetProperty("rp_major").GetString());
        Assert.Equal("1", rv.GetProperty("rp_open").GetString());
        Assert.StartsWith("Yes", rv.GetProperty("rp_followup").GetString());
    }
}
