using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Torqd.Api.Data;
using Torqd.Api.Engineering;

namespace Torqd.Tests;

public class DrawingMatchTests
{
    [Theory]
    [InlineData("S0387-A0252L", "S0387-A0252L", true)]
    [InlineData("S0387-A0252L", "S0387-A0252L-DP", true)]
    [InlineData("S0387-A0252L-DP", "s0387-a0252l", true)]
    [InlineData("S0387-A0252L", "S0387-B0252L", true)]
    [InlineData("S0387-A0252L", "S0387-B0252L-DP", true)]
    [InlineData("S0387-A0252L", "S0387-A0252R", false)]
    [InlineData("S0387-A0252L", "S9999-A0252L", false)]
    [InlineData("", "S0387-A0252L", false)]
    public void Jinbo_part_matches_exact_trailing_dp_and_letter_after_dash(string part, string drawing, bool match) =>
        Assert.Equal(match, DrawingMatch.JinboMatches(part, drawing));

    [Fact]
    public void Old_drawings_are_recognized_and_labels_prefer_a_set_vendor()
    {
        Assert.True(DrawingMatch.IsOld("S0387-A0252L OLD", null, null));
        Assert.True(DrawingMatch.IsOld("S0387-A0252L", null, "J project/OLD"));
        Assert.False(DrawingMatch.IsOld("SOLD-1", "Golden", "Folder"));
        Assert.Equal("Jinbo", DrawingMatch.Label(null, "J project", null));
        Assert.Equal("Sensen", DrawingMatch.Label(null, "CSA/Sensen drawings", null));
        Assert.Equal("Jinbo", DrawingMatch.Label("Jinbo", "Sensen", null));
        Assert.Null(DrawingMatch.Label(null, "CSA Drawings", "NAPA"));
        Assert.Equal(["S0387-A0252L", "S0400-A1000"], DrawingMatch.Tokens("S0387-A0252L, S0400-A1000"));
    }
}

[Collection("db")]
public class JinboCsaTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;
    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    static byte[] Text(string s) => Encoding.UTF8.GetBytes(s);

    [Fact]
    public async Task Jinbo_part_number_is_saved_and_blank_stays_blank()
    {
        var c = await app.SetupAdminAsync();
        var line = (await Json(await c.PostAsJsonAsync("/api/eng/lines", new { name = "CSA", description = (string?)null, isHidden = false }))).GetProperty("id").GetGuid();
        var part = (await Json(await c.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = "33NS1106", description = "CSA", drawingNumber = (string?)null, customer = (string?)null, notes = (string?)null }))).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync($"/api/eng/parts/{part}/assembly", new { values = new Dictionary<string, string?> { ["jinboPn"] = new string('J', 501) } })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/eng/parts/{part}/assembly", new { values = new Dictionary<string, string?> { ["jinboPn"] = " S0387-A0252L, S0400-A1000 ", ["sensenNumber"] = "9212-0001" } })).StatusCode);
        var values = (await Json(await c.GetAsync($"/api/eng/parts/{part}"))).GetProperty("assembly").GetProperty("values");
        Assert.Equal("S0387-A0252L, S0400-A1000", values.GetProperty("jinboPn").GetString());
        Assert.Equal("9212-0001", values.GetProperty("sensenNumber").GetString());
        Assert.Equal(JsonValueKind.Null, values.GetProperty("springSeatPn").ValueKind);
        Assert.Equal(JsonValueKind.Null, values.GetProperty("oreillyPn").ValueKind);
        Assert.Equal(JsonValueKind.Null, values.GetProperty("topNutPn").ValueKind);

        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/eng/parts/{part}/assembly", new { values = new Dictionary<string, string?> { ["springSeatPn"] = "SS-1", ["topNutPn"] = "19063006G", ["springPn"] = "15060126" } })).StatusCode);
        values = (await Json(await c.GetAsync($"/api/eng/parts/{part}"))).GetProperty("assembly").GetProperty("values");
        Assert.Equal("S0387-A0252L, S0400-A1000", values.GetProperty("jinboPn").GetString());
        Assert.Equal("SS-1", values.GetProperty("springSeatPn").GetString());
        Assert.Equal("19063006G", values.GetProperty("topNutPn").GetString());
        Assert.Equal("15060126", values.GetProperty("springPn").GetString());
        Assert.Equal(JsonValueKind.Null, values.GetProperty("springRestPn").ValueKind);
        Assert.Equal(JsonValueKind.Null, values.GetProperty("topMountPn").ValueKind);

        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/eng/parts/{part}/assembly", new { values = new Dictionary<string, string?> { ["jinboPn"] = "  " } })).StatusCode);
        values = (await Json(await c.GetAsync($"/api/eng/parts/{part}"))).GetProperty("assembly").GetProperty("values");
        Assert.Equal(JsonValueKind.Null, values.GetProperty("jinboPn").ValueKind);
        Assert.Equal("9212-0001", values.GetProperty("sensenNumber").GetString());
        Assert.Equal("SS-1", values.GetProperty("springSeatPn").GetString());
    }

    [Fact]
    public async Task Linker_keeps_sensen_adds_jinbo_and_a_work_order_can_choose()
    {
        var c = await app.SetupAdminAsync();
        var line = (await Json(await c.PostAsJsonAsync("/api/eng/lines", new { name = "CSA", description = (string?)null, isHidden = false }))).GetProperty("id").GetGuid();
        var part = (await Json(await c.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = "33NS1106", description = "CSA", drawingNumber = (string?)null, customer = (string?)null, notes = (string?)null }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/eng/parts/{part}/assembly", new { values = new Dictionary<string, string?> { ["sensenNumber"] = "9212-0001", ["jinboPn"] = "S0387-A0252L, S0400-A1000" } })).StatusCode);

        var sensenFolder = (await Json(await c.PostAsJsonAsync("/api/eng/drawings/folders", new { name = "Sensen" }))).GetProperty("id").GetGuid();
        var jinboFolder = (await Json(await c.PostAsJsonAsync("/api/eng/drawings/folders", new { name = "J project" }))).GetProperty("id").GetGuid();
        var oldFolder = (await Json(await c.PostAsJsonAsync("/api/eng/drawings/folders", new { name = "OLD" }))).GetProperty("id").GetGuid();
        var fileFolder = (await Json(await c.PostAsJsonAsync("/api/files/folders", new { name = "J project" }))).GetProperty("id").GetGuid();

        async Task<Guid> Import(string number, Guid folder, string? vendor, string bytes)
        {
            var form = new MultipartFormDataContent
            {
                { new StringContent("Released"), "status" },
                { new ByteArrayContent(Text(bytes)), "files", number + ".pdf" },
                { new StringContent(number), "numbers" },
                { new StringContent("A"), "revisions" },
                { new StringContent(folder.ToString()), "folderId" },
            };
            var imported = await Json(await c.PostAsync("/api/eng/drawings/import", form));
            var id = imported.GetProperty("results")[0].GetProperty("id").GetGuid();
            if (vendor is not null)
                Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/eng/drawings/{id}", new { drawingNumber = number, title = (string?)null, productLineId = (Guid?)null, vendor })).StatusCode);
            return id;
        }

        var sensen = await Import("9212-0001", sensenFolder, "Sensen", "%PDF-sensen");
        var dp = await Import("S0387-A0252L-DP", jinboFolder, "Jinbo", "%PDF-dp");
        var right = await Import("S0387-A0252R", jinboFolder, "Jinbo", "%PDF-right");
        var otherFamily = await Import("S0400-B1000", jinboFolder, "Jinbo", "%PDF-other");
        var unrelated = await Import("S9999-A0001", jinboFolder, "Jinbo", "%PDF-no");
        var old = await Import("S0387-A0252L", oldFolder, "Jinbo", "%PDF-old");

        var upload = new MultipartFormDataContent
        {
            { new StringContent(fileFolder.ToString()), "folderId" },
            { new StringContent("new"), "mode" },
            { new ByteArrayContent(Text("%PDF-jinbo-file")), "files", "S0387-B0252L.pdf" },
            { new StringContent("S0387-B0252L.pdf"), "paths" },
        };
        var fileId = (await Json(await c.PostAsync("/api/files/upload", upload))).GetProperty("results")[0].GetProperty("fileId").GetGuid();
        var fromFile = await Json(await c.PostAsJsonAsync("/api/eng/drawings/from-file", new { fileId, drawingNumber = "S0387-B0252L", title = (string?)null, vendor = "Jinbo", folderId = jinboFolder }));
        var variant = fromFile.GetProperty("id").GetGuid();
        var variantRev = fromFile.GetProperty("revisionId").GetGuid();
        Assert.Equal("%PDF-jinbo-file", await (await c.GetAsync($"/api/eng/drawings/revisions/{variantRev}/file")).Content.ReadAsStringAsync());
        Assert.Equal("%PDF-jinbo-file", await (await c.GetAsync($"/api/files/{fileId}/download")).Content.ReadAsStringAsync());

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TorqdDb>();
            var rev = await db.DrawingRevisions.AsNoTracking().SingleAsync(r => r.Id == variantRev);
            var ver = await db.FileVersions.AsNoTracking().SingleAsync(v => v.FileId == fileId);
            Assert.Equal("", rev.StorageKey);
            Assert.False(string.IsNullOrEmpty(ver.StorageKey));
            Assert.Equal(fileId, await db.Drawings.Where(d => d.Id == variant).Select(d => d.SourceFileId).SingleAsync());
        }

        var preview = await Json(await c.PostAsJsonAsync("/api/eng/links/preview", new { productLineId = line }));
        var matched = preview.GetProperty("matches").EnumerateArray().Select(m => m.GetProperty("drawingId").GetGuid()).ToHashSet();
        Assert.Contains(sensen, matched);
        Assert.Contains(dp, matched);
        Assert.Contains(variant, matched);
        Assert.Contains(otherFamily, matched);
        Assert.DoesNotContain(right, matched);
        Assert.DoesNotContain(unrelated, matched);
        Assert.DoesNotContain(old, matched);
        Assert.Equal("Sensen #", preview.GetProperty("matches").EnumerateArray().Single(m => m.GetProperty("drawingId").GetGuid() == sensen).GetProperty("via").GetString());
        Assert.Equal("Jinbo part #", preview.GetProperty("matches").EnumerateArray().Single(m => m.GetProperty("drawingId").GetGuid() == variant).GetProperty("via").GetString());

        var pairs = preview.GetProperty("matches").EnumerateArray().Select(m => new { partId = m.GetProperty("partId").GetGuid(), drawingId = m.GetProperty("drawingId").GetGuid() }).ToList();
        var apply = await Json(await c.PostAsJsonAsync("/api/eng/links/apply", new { pairs }));
        Assert.Equal(4, apply.GetProperty("linked").GetInt32());
        var linked = (await Json(await c.GetAsync($"/api/eng/parts/{part}"))).GetProperty("drawings").EnumerateArray().ToList();
        Assert.Equal(4, linked.Count);
        Assert.Contains(linked, d => d.GetProperty("id").GetGuid() == sensen && d.GetProperty("method").GetString() == "sensen" && d.GetProperty("source").GetString() == "Sensen");
        Assert.Contains(linked, d => d.GetProperty("id").GetGuid() == variant && d.GetProperty("method").GetString() == "jinbo" && d.GetProperty("source").GetString() == "Jinbo");

        var again = await Import("S0387-C0252L", jinboFolder, "Jinbo", "%PDF-c");
        var second = await Json(await c.PostAsJsonAsync("/api/eng/links/preview", new { productLineId = line }));
        var secondIds = second.GetProperty("matches").EnumerateArray().Select(m => m.GetProperty("drawingId").GetGuid()).ToList();
        Assert.Equal([again], secondIds);
        Assert.Contains(second.GetProperty("alreadyLinked").EnumerateArray(), a => a.GetProperty("partId").GetGuid() == part);
        var added = await Json(await c.PostAsJsonAsync("/api/eng/links/apply", new { pairs = new[] { new { partId = part, drawingId = again } } }));
        Assert.Equal(1, added.GetProperty("linked").GetInt32());
        var rerun = await Json(await c.PostAsJsonAsync("/api/eng/links/apply", new { pairs = new[] { new { partId = part, drawingId = sensen }, new { partId = part, drawingId = again } } }));
        Assert.Equal(0, rerun.GetProperty("linked").GetInt32());
        var after = (await Json(await c.GetAsync($"/api/eng/parts/{part}"))).GetProperty("drawings").EnumerateArray().Select(d => d.GetProperty("id").GetGuid()).ToHashSet();
        Assert.Equal(5, after.Count);
        Assert.Contains(sensen, after);
        Assert.Contains(variant, after);
        Assert.Contains(again, after);

        var fai = (await Json(await c.PostAsJsonAsync("/api/wo-types", new { name = "Test FAI", prefix = "TF", kind = "fai", color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();
        var order = (await Json(await c.PostAsJsonAsync("/api/wo", new { typeId = fai, title = "CSA unit", partId = part, signOffRequired = false }))).GetProperty("id").GetGuid();
        var detail = await Json(await c.GetAsync($"/api/wo/{order}"));
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("drawing").ValueKind);
        Assert.Equal(0, detail.GetProperty("drawings").GetArrayLength());
        var offered = detail.GetProperty("partDrawings").EnumerateArray().Select(d => d.GetProperty("source").GetString()).ToHashSet();
        Assert.Contains("Jinbo", offered);
        Assert.Contains("Sensen", offered);

        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/wo/{order}/drawings", new { drawingId = variant })).StatusCode);
        Assert.Equal("%PDF-jinbo-file", await (await c.GetAsync($"/api/wo/{order}/drawing/file?drawingId={variant}")).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/wo/{order}/drawings/{variant}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/wo/{order}/drawings", new { drawingId = sensen })).StatusCode);
        var chosen = await Json(await c.GetAsync($"/api/wo/{order}"));
        Assert.Equal("9212-0001", chosen.GetProperty("drawing").GetProperty("number").GetString());
        Assert.Equal("Sensen", chosen.GetProperty("drawing").GetProperty("source").GetString());
        Assert.Equal("%PDF-sensen", await (await c.GetAsync($"/api/wo/{order}/drawing/file?drawingId={sensen}")).Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/files/{fileId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/eng/drawings/revisions/{variantRev}/file")).StatusCode);
        var still = await Json(await c.GetAsync($"/api/eng/drawings/{variant}"));
        Assert.Equal("S0387-B0252L", still.GetProperty("drawingNumber").GetString());
        Assert.Equal(JsonValueKind.Null, still.GetProperty("sourceFileId").ValueKind);
    }
}
