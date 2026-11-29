using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;

namespace Torqd.Tests;

[Collection("db")]
public class AssemblyTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;
    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    static async Task<Guid> Id(HttpResponseMessage r) { Assert.Equal(HttpStatusCode.Created, r.StatusCode); return (await Json(r)).GetProperty("id").GetGuid(); }

    static byte[] Workbook()
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("CSA Assemblies");
        string[] h = ["OREILLY PN", "NAPA PN", "NAPA CA PN", "NISSAN PN", "NAPA US PN", "DRAWING NUMBER (SENSEN #)", "TOP NUT PN", "SPRING PN", "SPRING SEAT PN", "SPRING REST PN", "TOP MOUNT PN", "UPC CODE"];
        for (var i = 0; i < h.Length; i++) ws.Cell(1, i + 1).Value = h[i];
        string?[][] rows =
        [
            ["33NS1106", null, "90201373X", "E6C10-4Z0CJNW", "LS57036", "9212-0001", "19063006G", "15060126", null, "18020684", "A2955", "816501021105"],
            ["33XX0000", null, null, null, null, "9299-9999", "N1", null, null, null, null, null],
        ];
        for (var r = 0; r < rows.Length; r++) for (var c = 0; c < h.Length; c++) if (rows[r][c] is { } v) ws.Cell(r + 2, c + 1).SetValue(v);
        var ms = new MemoryStream(); wb.SaveAs(ms); return ms.ToArray();
    }

    static async Task<JsonElement> Import(HttpClient c, Guid line, bool confirm)
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(Workbook()), "file", "TORQD-CSA-assemblies.xlsx" }, { new StringContent(line.ToString()), "lineId" }, { new StringContent(confirm ? "true" : "false"), "confirm" } };
        var r = await c.PostAsync("/api/eng/assemblies/import", form);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return await Json(r);
    }

    [Fact]
    public async Task Assembly_import_fills_existing_parts_only_and_shows_the_sensen_drawing_for_CSA()
    {
        var c = await app.SetupAdminAsync();
        var csa = await Id(await c.PostAsJsonAsync("/api/eng/lines", new { name = "CSA", description = (string?)null, isHidden = false }));
        var other = await Id(await c.PostAsJsonAsync("/api/eng/lines", new { name = "Shocks", description = (string?)null, isHidden = false }));
        var part = await Id(await c.PostAsJsonAsync("/api/eng/parts", new { productLineId = csa, partNumber = "33NS1106", description = "CSA", drawingNumber = (string?)null, customer = "O'Reilly Auto Parts", notes = (string?)null }));
        var shock = await Id(await c.PostAsJsonAsync("/api/eng/parts", new { productLineId = other, partNumber = "33XX0000", description = "Shock", drawingNumber = (string?)null, customer = (string?)null, notes = (string?)null }));
        var dform = new MultipartFormDataContent { { new StringContent("Released"), "status" }, { new ByteArrayContent(Encoding.UTF8.GetBytes("%PDF")), "files", "9212-0001.pdf" }, { new StringContent("9212-0001"), "numbers" }, { new StringContent("A"), "revisions" } };
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync("/api/eng/drawings/import", dform)).StatusCode);

        var preview = await Import(c, csa, false);
        Assert.False(preview.GetProperty("saved").GetBoolean());
        Assert.Equal(1, preview.GetProperty("changed").GetInt32());
        Assert.Equal(1, preview.GetProperty("rowsWithoutPart").GetInt32()); // 33XX0000 is in another line
        Assert.Equal(JsonValueKind.Null, (await Json(await c.GetAsync($"/api/eng/parts/{part}"))).GetProperty("assembly").ValueKind);

        var saved = await Import(c, csa, true);
        Assert.True(saved.GetProperty("saved").GetBoolean());
        var d = await Json(await c.GetAsync($"/api/eng/parts/{part}"));
        var v = d.GetProperty("assembly").GetProperty("values");
        Assert.Equal("19063006G", v.GetProperty("topNutPn").GetString());
        Assert.Equal("15060126", v.GetProperty("springPn").GetString());
        Assert.Equal("18020684", v.GetProperty("springRestPn").GetString());
        Assert.Equal("A2955", v.GetProperty("topMountPn").GetString());
        Assert.Equal(JsonValueKind.Null, v.GetProperty("springSeatPn").ValueKind);
        Assert.Equal("816501021105", d.GetProperty("upc").GetString()); // blank part UPC filled from UPC CODE
        Assert.Equal("9212-0001", d.GetProperty("assembly").GetProperty("sensenDrawing").GetProperty("drawingNumber").GetString());
        Assert.Equal(0, d.GetProperty("drawings").GetArrayLength()); // shown, never linked
        Assert.Equal(JsonValueKind.Null, (await Json(await c.GetAsync($"/api/eng/parts/{shock}"))).GetProperty("assembly").ValueKind);
        Assert.Equal(0, (await Import(c, csa, false)).GetProperty("changed").GetInt32()); // rerun: no change

        // editable by hand; clearing everything removes it
        var put = await c.PutAsJsonAsync($"/api/eng/parts/{part}/assembly", new { values = new Dictionary<string, string?> { ["springSeatPn"] = "SS-1", ["topNutPn"] = "19063006G" } });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        v = (await Json(await c.GetAsync($"/api/eng/parts/{part}"))).GetProperty("assembly").GetProperty("values");
        Assert.Equal("SS-1", v.GetProperty("springSeatPn").GetString());
        Assert.Equal("A2955", v.GetProperty("topMountPn").GetString());
        var all = new Dictionary<string, string?> { ["oreillyPn"] = null, ["napaPn"] = null, ["napaCaPn"] = null, ["nissanPn"] = null, ["napaUsPn"] = null, ["sensenNumber"] = null, ["topNutPn"] = null, ["springPn"] = null, ["springSeatPn"] = null, ["springRestPn"] = null, ["topMountPn"] = null };
        await c.PutAsJsonAsync($"/api/eng/parts/{part}/assembly", new { values = all });
        Assert.Equal(JsonValueKind.Null, (await Json(await c.GetAsync($"/api/eng/parts/{part}"))).GetProperty("assembly").ValueKind);

        // a part in another line never gets the SENSEN drawing shown (CSA only)
        await c.PutAsJsonAsync($"/api/eng/parts/{shock}/assembly", new { values = new Dictionary<string, string?> { ["sensenNumber"] = "9212-0001" } });
        Assert.Equal(JsonValueKind.Null, (await Json(await c.GetAsync($"/api/eng/parts/{shock}"))).GetProperty("assembly").GetProperty("sensenDrawing").ValueKind);
        var parts = await Json(await c.GetAsync($"/api/eng/parts?lineId={csa}"));
        Assert.Equal(1, parts.GetProperty("rows").GetArrayLength());
    }
}
