using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Torqd.Api.Forms.Built;

namespace Torqd.Tests;

[Collection("db")]
public class BuiltFormFormatTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public void The_embedded_format_policy_matches_the_one_in_docs()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "docs", "format-policy.rules.json"))) root = Path.GetDirectoryName(root)!;
        Assert.Equal(File.ReadAllText(Path.Combine(root, "docs", "format-policy.rules.json")),
            File.ReadAllText(Path.Combine(root, "server", "Torqd.Api", "Forms", "Built", "format-policy.rules.json")));
    }

    [Theory]
    [InlineData("FRM-GEN-001", true)]
    [InlineData("PRO-VIS-014", true)]
    [InlineData("FRM-QUA-012", false)]   // QUA is not a listed subject
    [InlineData("XYZ-GEN-001", false)]   // XYZ is not a listed type
    [InlineData("FRM-GEN-01", false)]
    [InlineData("frm-gen-001", false)]
    public void Document_IDs_follow_the_policy(string id, bool ok) => Assert.Equal(ok, FormatRules.DocumentIdProblems(id).Count == 0);

    [Fact]
    public async Task Release_needs_a_policy_Document_ID_and_a_single_letter_Rev_chosen_by_the_releaser_and_sections_are_not_checked()
    {
        var c = await app.SetupAdminAsync();
        var r = await c.PostAsJsonAsync("/api/forms/built", new { title = "Test Format", documentId = "FRM-QUA-012" });
        var id = (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/forms/built/{id}/definition", new { definition = BuiltFormsTests.Definition() })).StatusCode);
        await Release(c, id, "A", HttpStatusCode.BadRequest);
        var check = await c.GetFromJsonAsync<JsonElement>($"/api/forms/built/{id}/check?rev=A");
        Assert.Contains(check.GetProperty("problems").EnumerateArray(), p => p.GetString()!.Contains("QUA"));
        Assert.False(check.TryGetProperty("notes", out _));

        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/forms/built/{id}", new { title = "Test Format", documentId = "FRM-GEN-012" })).StatusCode);
        await Release(c, id, "AA", HttpStatusCode.BadRequest);
        await Release(c, id, "B", HttpStatusCode.OK);
        // The person releasing chooses the Rev: keeping the same letter is allowed and no order is forced.
        await Release(c, id, "B", HttpStatusCode.OK);
        await Release(c, id, "A", HttpStatusCode.OK);
    }

    static async Task Release(HttpClient c, Guid id, string rev, HttpStatusCode want) =>
        Assert.Equal(want, (await c.PostAsJsonAsync($"/api/forms/built/{id}/release", new { rev, changeDescription = $"Release {rev}", password = "test-password-1" })).StatusCode);
}
