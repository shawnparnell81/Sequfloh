using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Torqd.Tests;

[Collection("db")]
public class PreferenceDisplayTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task Text_size_columns_and_saved_views_are_kept_on_the_account()
    {
        var c = await app.SetupAdminAsync();
        var saved = await c.PutAsJsonAsync("/api/me/preferences", new
        {
            look = new { accent = (string?)null, contrast = false, soft = false, text = "large", compact = true },
            columns = new Dictionary<string, string[]> { ["wo"] = ["number", "status", "-time"] },
            views = new[] { new { name = "My open FAIs", status = "open", typeId = "", q = "", sort = "due", mine = true, fai = true } },
        });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var back = await Json(await c.GetAsync("/api/me/preferences"));
        Assert.Equal("large", back.GetProperty("look").GetProperty("text").GetString());
        Assert.True(back.GetProperty("look").GetProperty("compact").GetBoolean());
        Assert.Equal("-time", back.GetProperty("columns").GetProperty("wo")[2].GetString());
        Assert.Equal("My open FAIs", back.GetProperty("views")[0].GetProperty("name").GetString());
        Assert.True(back.GetProperty("views")[0].GetProperty("fai").GetBoolean());
    }

    [Fact]
    public async Task A_bad_text_size_or_nameless_view_is_refused()
    {
        var c = await app.SetupAdminAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/me/preferences", new { look = new { text = "huge" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/me/preferences", new { views = new[] { new { name = " " } } })).StatusCode);
    }
}
