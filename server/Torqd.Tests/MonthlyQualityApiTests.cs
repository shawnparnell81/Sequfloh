using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Torqd.Tests;

[Collection("db")]
public class MonthlyQualityApiTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;
    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    const string Root = "/api/reports/quality";

    static async Task<HttpResponseMessage> Upload(HttpClient c, Guid id, string type, string fixture)
    {
        var file = new ByteArrayContent(await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture)));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        var form = new MultipartFormDataContent { { file, "file", fixture }, { new StringContent(type), "type" } };
        return await c.PostAsync($"{Root}/{id}/sources", form);
    }

    [Fact]
    public async Task A_draft_can_be_deleted_but_a_final_report_cannot()
    {
        var c = await app.SetupAdminAsync();
        var draft = (await Json(await c.PostAsJsonAsync(Root, new { year = 2026, month = 1 }))).GetProperty("id").GetGuid();
        var inTrend = (await Json(await c.PostAsJsonAsync(Root, new { year = 2026, month = 7 }))).GetProperty("id").GetGuid();
        var final = (await Json(await c.PostAsJsonAsync(Root, new { year = 2026, month = 8 }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"{Root}/{final}/finalize", null)).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await c.DeleteAsync($"{Root}/{final}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.DeleteAsync($"{Root}/{inTrend}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.DeleteAsync($"{Root}/{draft}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"{Root}/{draft}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.DeleteAsync($"{Root}/{draft}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"{Root}/{final}")).StatusCode);
    }

    [Fact]
    public async Task Uploads_fill_the_report_overrides_are_kept_and_it_exports_finalizes_and_reopens()
    {
        var c = await app.SetupAdminAsync();
        Assert.Equal(5, (await Json(await c.GetAsync($"{Root}/sources"))).GetArrayLength());
        var made = await c.PostAsJsonAsync(Root, new { year = 2026, month = 9, copyText = false });
        Assert.Equal(HttpStatusCode.OK, made.StatusCode);
        var id = (await Json(made)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(Root, new { year = 2026, month = 9 })).StatusCode); // one per month

        // a new report is blank: nothing is made up
        var start = (await Json(await c.GetAsync($"{Root}/{id}"))).GetProperty("body");
        Assert.Equal(JsonValueKind.Null, start.GetProperty("totalClaimsProcessed").ValueKind);
        Assert.Equal(0, start.GetProperty("firstArticle").GetArrayLength());

        foreach (var (type, fx) in new[] { ("labor-claims", "labor-claims-fake.xlsx"), ("product-alerts", "product-alerts-fake.xlsx"), ("engineering-fai", "engineering-fai-fake.xlsx"), ("oreilly-raw", "labor-claims-fake.xlsx"), ("ncr-log", "product-alerts-fake.xlsx") })
        {
            var up = await Upload(c, id, type, fx);
            Assert.True(up.IsSuccessStatusCode, await up.Content.ReadAsStringAsync());
        }
        var detail = await Json(await c.GetAsync($"{Root}/{id}"));
        var body = detail.GetProperty("body");
        Assert.Equal(1, body.GetProperty("totalClaimsProcessed").GetInt32());
        Assert.Equal(1, body.GetProperty("claimsApproved").GetInt32());
        Assert.Equal(0, body.GetProperty("claimsDenied").GetInt32());
        Assert.Equal(1, body.GetProperty("totalClaimsRaw").GetInt32());
        Assert.Equal(125m, body.GetProperty("laborAmountRequested").GetDecimal());
        Assert.Equal(1, body.GetProperty("alertsTotal").GetInt32());
        Assert.Equal(3, body.GetProperty("firstArticle").GetArrayLength());
        Assert.Contains("labor-claims-fake.xlsx", body.GetProperty("origin").GetProperty("totalClaimsProcessed").GetProperty("fileName").GetString());
        Assert.Equal(0, body.GetProperty("ncrs").GetArrayLength()); // 6.6 stays manual; the NCR log is stored only
        var files = detail.GetProperty("files").EnumerateArray().ToList();
        Assert.Equal(5, files.Count);
        Assert.False(files.First(f => f.GetProperty("fileType").GetString() == "ncr-log").GetProperty("result").GetProperty("applied").GetBoolean());
        Assert.True(files.First(f => f.GetProperty("fileType").GetString() == "oreilly-raw").GetProperty("result").GetProperty("applied").GetBoolean());

        // a typed value overrides the import and a re-upload leaves it
        var put = await c.PutAsJsonAsync($"{Root}/{id}", new
        {
            flatRate = 80m,
            body = new
            {
                departmentStatus = "Yellow", primaryAchievement = "Cleared the made-up queue.", criticalRisks = new[] { "A made-up blocker." },
                totalClaimsProcessed = 9, claimsApproved = 1, claimsDenied = 0, alertsTotal = 1, alertsOpen = 0, firstArticle = body.GetProperty("firstArticle"),
            },
        });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.True((await Json(put)).GetProperty("body").GetProperty("origin").GetProperty("totalClaimsProcessed").GetProperty("overridden").GetBoolean());
        Assert.True((await Upload(c, id, "labor-claims", "labor-claims-fake.xlsx")).IsSuccessStatusCode);
        body = (await Json(await c.GetAsync($"{Root}/{id}"))).GetProperty("body");
        Assert.Equal(9, body.GetProperty("totalClaimsProcessed").GetInt32());
        Assert.Equal("1", body.GetProperty("origin").GetProperty("totalClaimsProcessed").GetProperty("computed").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync($"{Root}/{id}", new { flatRate = 80m, body = new { departmentStatus = "Blue" } })).StatusCode);

        // Word and PDF in the template layout, charts drawn
        var pdf = await c.GetAsync($"{Root}/{id}/pdf");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        var pdfBytes = await pdf.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdfBytes[..5]));
        var docx = await c.GetAsync($"{Root}/{id}/docx");
        using var zip = new ZipArchive(new MemoryStream(await docx.Content.ReadAsByteArrayAsync()));
        var xml = new StreamReader(zip.GetEntry("word/document.xml")!.Open()).ReadToEnd();
        Assert.Contains("Cleared the made-up queue.", xml);
        Assert.Contains("a:blip", xml);
        var chart = await c.GetAsync($"{Root}/{id}/images/trend");
        Assert.Equal("image/jpeg", chart.Content.Headers.ContentType?.MediaType);

        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"{Root}/{id}/finalize", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync($"{Root}/{id}", new { flatRate = 80m, body = new { primaryAchievement = "nope" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(c, id, "labor-claims", "labor-claims-fake.xlsx")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"{Root}/{id}/reopen", new { reason = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"{Root}/{id}/reopen", new { reason = "Made-up correction" })).StatusCode);

        // the next month starts with the document header copied; this month shows in its trend
        var oct = await Json(await c.PostAsJsonAsync(Root, new { year = 2026, month = 10, copyText = true }));
        Assert.True(string.IsNullOrEmpty(oct.GetProperty("body").GetProperty("primaryAchievement").GetString())); // only the document header carries over
        Assert.False(string.IsNullOrEmpty(oct.GetProperty("body").GetProperty("documentId").GetString()));
        Assert.Contains(oct.GetProperty("trend").EnumerateArray(), t => t.GetProperty("month").GetInt32() == 9 && t.GetProperty("hasReport").GetBoolean());
        Assert.Equal(2, (await Json(await c.GetAsync(Root))).GetArrayLength());
        // the existing monthly report is untouched
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/reports?kind=monthly")).StatusCode);
    }
}
