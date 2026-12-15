using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Torqd.Tests;

[Collection("db")]
public class WorkflowFixesTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    static async Task<Guid> Folder(HttpClient c, string name) =>
        (await Json(await c.PostAsJsonAsync("/api/eng/drawings/folders", new { name }))).GetProperty("id").GetGuid();

    static async Task<Guid> Import(HttpClient c, string number, Guid folder)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent("Released"), "status" },
            { new ByteArrayContent(Encoding.UTF8.GetBytes("%PDF-" + number)), "files", number + ".pdf" },
            { new StringContent(number), "numbers" },
            { new StringContent("A"), "revisions" },
            { new StringContent(folder.ToString()), "folderId" },
        };
        return (await Json(await c.PostAsync("/api/eng/drawings/import", form))).GetProperty("results")[0].GetProperty("id").GetGuid();
    }

    static async Task<Guid> Part(HttpClient c, Guid line, string number) =>
        (await Json(await c.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = number, description = "Test", drawingNumber = (string?)null, customer = (string?)null, notes = (string?)null }))).GetProperty("id").GetGuid();

    [Fact]
    public async Task An_OLD_drawing_is_not_offered_when_the_part_has_a_current_one_and_can_be_re_pointed()
    {
        var c = await app.SetupAdminAsync();
        var line = (await Json(await c.PostAsJsonAsync("/api/eng/lines", new { name = "Test line", description = (string?)null, isHidden = false }))).GetProperty("id").GetGuid();
        var main = await Folder(c, "Current");
        var oldFolder = await Folder(c, "OLD");
        var current = await Import(c, "WF-100", main);
        var old = await Import(c, "WF-100 OLD", oldFolder);
        var both = await Part(c, line, "WF-PART-BOTH");
        var onlyOld = await Part(c, line, "WF-PART-OLD");
        await c.PutAsJsonAsync($"/api/eng/parts/{both}/link", new { drawingId = old });
        await c.PutAsJsonAsync($"/api/eng/parts/{both}/link", new { drawingId = current, add = true });
        await c.PutAsJsonAsync($"/api/eng/parts/{onlyOld}/link", new { drawingId = old });

        var picks = await Json(await c.GetAsync($"/api/wo/parts/{both}/drawings"));
        Assert.Equal(1, picks.GetArrayLength());
        Assert.Equal(current, picks[0].GetProperty("id").GetGuid());
        Assert.False(picks[0].GetProperty("isOld").GetBoolean());

        // With nothing else to offer, the OLD drawing stays listed and says so.
        var fallback = await Json(await c.GetAsync($"/api/wo/parts/{onlyOld}/drawings"));
        Assert.Equal(old, fallback[0].GetProperty("id").GetGuid());
        Assert.True(fallback[0].GetProperty("isOld").GetBoolean());

        // Only the part with nothing but an OLD drawing is listed, with the current drawing of the same number.
        var stuck = await Json(await c.GetAsync("/api/eng/drawings/old-links"));
        Assert.Equal(1, stuck.GetArrayLength());
        Assert.Equal(onlyOld, stuck[0].GetProperty("partId").GetGuid());
        Assert.Equal(current, stuck[0].GetProperty("newDrawingId").GetGuid());

        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/eng/parts/{onlyOld}/link", new { drawingId = current })).StatusCode);
        Assert.Equal(0, (await Json(await c.GetAsync("/api/eng/drawings/old-links"))).GetArrayLength());
        Assert.Equal(current, (await Json(await c.GetAsync($"/api/wo/parts/{onlyOld}/drawings")))[0].GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task An_open_FAI_order_lists_what_it_is_missing_and_other_orders_do_not()
    {
        var c = await app.SetupAdminAsync();
        async Task<Guid> Type(string name, string prefix, string kind) =>
            (await Json(await c.PostAsJsonAsync("/api/wo-types", new { name, prefix, kind, color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();
        var fai = await Type("Test FAI", "TF", "fai");
        var std = await Type("Test standard", "TS", "standard");
        async Task<string> Number(Guid t)
        {
            var r = await c.PostAsJsonAsync("/api/wo", new { typeId = t, title = "Test order", partId = (Guid?)null, quantity = (int?)null });
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);
            return (await Json(r)).GetProperty("number").GetString()!;
        }
        var faiNo = await Number(fai);
        var stdNo = await Number(std);

        var list = (await Json(await c.GetAsync("/api/wo?status=open"))).EnumerateArray().ToList();
        var f = list.Single(x => x.GetProperty("number").GetString() == faiNo);
        var gaps = f.GetProperty("faiGaps").EnumerateArray().Select(x => x.GetString()).ToList();
        Assert.Contains("No drawing linked", gaps);
        Assert.Contains("No validation form picked", gaps);
        Assert.Equal(0, list.Single(x => x.GetProperty("number").GetString() == stdNo).GetProperty("faiGaps").GetArrayLength());
    }
}
