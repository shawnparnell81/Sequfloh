using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Torqd.Tests;

/// <summary>Profile photos and the status dot: each person sets their own, everyone signed in sees them.</summary>
[Collection("db")]
public class FaceTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];

    [Fact]
    public async Task A_person_sets_and_clears_their_photo_and_status()
    {
        var c = await app.SetupAdminAsync();
        var me = await Json(await c.GetAsync("/api/me"));
        var id = me.GetProperty("id").GetString();
        Assert.Equal(JsonValueKind.Null, me.GetProperty("photoAt").ValueKind);
        Assert.Equal(0, (await Json(await c.GetAsync("/api/people/faces"))).GetArrayLength());

        var bad = new MultipartFormDataContent { { new ByteArrayContent("<svg/>"u8.ToArray()), "file", "me.svg" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync("/api/me/photo", bad)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync("/api/me/photo", new MultipartFormDataContent { { new ByteArrayContent(Png), "file", "me.png" } })).StatusCode);
        var photo = await c.GetAsync($"/api/people/{id}/photo?v=1");
        Assert.Equal("image/png", photo.Content.Headers.ContentType?.MediaType);
        Assert.True(photo.Headers.CacheControl?.NoCache);
        var again = new HttpRequestMessage(HttpMethod.Get, $"/api/people/{id}/photo?v=1");
        again.Headers.TryAddWithoutValidation("If-None-Match", photo.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.NotModified, (await c.SendAsync(again)).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/me/presence", new { presence = "asleep" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync("/api/me/presence", new { presence = "Break" })).StatusCode);
        var face = (await Json(await c.GetAsync("/api/people/faces")))[0];
        Assert.Equal(id, face.GetProperty("id").GetString());
        Assert.Equal("break", face.GetProperty("presence").GetString());
        Assert.NotEqual(JsonValueKind.Null, face.GetProperty("photoAt").ValueKind);

        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Client().GetAsync($"/api/people/{id}/photo")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.DeleteAsync("/api/me/photo")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/people/{id}/photo")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync("/api/me/presence", new { presence = (string?)null })).StatusCode);
        Assert.Equal(0, (await Json(await c.GetAsync("/api/people/faces"))).GetArrayLength());
    }
}
