using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Torqd.Tests;

/// <summary>Admin · Company: blank by default, name, color, mode and logo, and who can change them.</summary>
[Collection("db")]
public class CompanyTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];

    [Fact]
    public async Task Company_settings_start_blank_and_save()
    {
        var c = await app.SetupAdminAsync();
        var anon = app.Client();
        var d = await Json(await anon.GetAsync("/api/company"));
        Assert.Equal(JsonValueKind.Null, d.GetProperty("name").ValueKind);
        Assert.Equal(JsonValueKind.Null, d.GetProperty("color").ValueKind);
        Assert.Equal(JsonValueKind.Null, d.GetProperty("logo").ValueKind);
        Assert.Equal("light", d.GetProperty("mode").GetString());

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/admin/company", new { name = "Test Co", color = "red", mode = "dark" })).StatusCode);
        var s = await Json(await c.PutAsJsonAsync("/api/admin/company", new { name = " Test Co ", color = "#AA0000", mode = "dark" }));
        Assert.Equal("Test Co", s.GetProperty("name").GetString());
        Assert.Equal("#aa0000", s.GetProperty("color").GetString());
        Assert.Equal("dark", s.GetProperty("mode").GetString());

        var bad = new MultipartFormDataContent { { new ByteArrayContent("<svg/>"u8.ToArray()), "file", "logo.svg" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync("/api/admin/company/logo", bad)).StatusCode);
        var up = await Json(await c.PostAsync("/api/admin/company/logo", new MultipartFormDataContent { { new ByteArrayContent(Png), "file", "logo.png" } }));
        Assert.NotEqual(JsonValueKind.Null, up.GetProperty("logo").ValueKind);
        var logo = await anon.GetAsync("/api/company/logo");
        Assert.Equal("image/png", logo.Content.Headers.ContentType?.MediaType);

        Assert.Equal(HttpStatusCode.OK, (await c.DeleteAsync("/api/admin/company/logo")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync("/api/company/logo")).StatusCode);
        var cleared = await Json(await c.PutAsJsonAsync("/api/admin/company", new { name = "", color = (string?)null, mode = "light" }));
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("name").ValueKind);
        Assert.Equal("light", cleared.GetProperty("mode").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PutAsJsonAsync("/api/admin/company", new { name = "X" })).StatusCode);
    }
}
