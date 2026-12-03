using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Torqd.Api.Data;
using Torqd.Api.Endpoints;
using Torqd.Api.Work;

namespace Torqd.Tests;

/// <summary>Admin · Settings and Dropdown lists, and the day clock's end-of-day rules.</summary>
[Collection("db")]
public class SettingsTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;
    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task Settings_default_off_save_validate_and_audit()
    {
        var c = await app.SetupAdminAsync();
        var all = await Json(await c.GetAsync("/api/admin/settings"));
        var v = all.GetProperty("values");
        foreach (var area in all.GetProperty("areas").EnumerateArray())
            foreach (var f in area.GetProperty("fields").EnumerateArray().Where(f => f.GetProperty("kind").GetString() == "bool"))
                Assert.False(v.GetProperty(area.GetProperty("key").GetString()!).GetProperty(f.GetProperty("key").GetString()!).GetBoolean());
        Assert.Equal(25, v.GetProperty("general").GetProperty("recordsPerPage").GetInt32());

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/admin/settings/general", new { recordsPerPage = 5 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/admin/settings/dayClock", new { endTime = "4pm" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PutAsJsonAsync("/api/admin/settings/nope", new { a = 1 })).StatusCode);
        var saved = await Json(await c.PutAsJsonAsync("/api/admin/settings/general", new { recordsPerPage = 50, favoritesEnabled = true }));
        Assert.Equal(50, saved.GetProperty("recordsPerPage").GetInt32());
        Assert.True(saved.GetProperty("favoritesEnabled").GetBoolean());
        var shared = await Json(await c.GetAsync("/api/settings"));
        Assert.Equal(50, shared.GetProperty("general").GetProperty("recordsPerPage").GetInt32());
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Client().PutAsJsonAsync("/api/admin/settings/general", new { recordsPerPage = 50 })).StatusCode);
    }

    [Fact]
    public async Task Dropdown_lists_seed_once_edit_and_custom_lists()
    {
        var c = await app.SetupAdminAsync();
        using (var scope = app.Services.CreateScope()) await DropdownListEndpoints.SeedAsync(scope.ServiceProvider.GetRequiredService<TorqdDb>());
        var lists = (await Json(await c.GetAsync("/api/admin/dropdowns"))).EnumerateArray().ToList();
        var wi = lists.First(l => l.GetProperty("key").GetString() == "work-instruction-types");
        Assert.Equal(6, wi.GetProperty("values").GetArrayLength());
        var id = wi.GetProperty("id").GetString();

        var values = wi.GetProperty("values").EnumerateArray().Take(2).Select(x => new { id = x.GetProperty("id").GetGuid(), label = x.GetProperty("label").GetString(), isActive = true, isDefault = false }).ToList();
        var put = await c.PutAsJsonAsync($"/api/admin/dropdowns/{id}", new { name = "Work instruction types", description = (string?)null, values = values.Append(new { id = Guid.Empty, label = "Added", isActive = true, isDefault = false }).Take(2).Append(new { id = Guid.NewGuid(), label = "Added", isActive = true, isDefault = false }) });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        // Re-seeding never touches a list that exists, so the edit stays.
        using (var scope = app.Services.CreateScope()) await DropdownListEndpoints.SeedAsync(scope.ServiceProvider.GetRequiredService<TorqdDb>());
        var active = (await Json(await c.GetAsync("/api/dropdowns"))).GetProperty("work-instruction-types");
        Assert.Equal(3, active.GetArrayLength());

        Assert.Equal(HttpStatusCode.Conflict, (await c.DeleteAsync($"/api/admin/dropdowns/{id}")).StatusCode);
        var custom = await Json(await c.PostAsJsonAsync("/api/admin/dropdowns", new { name = "Shelf", description = "x", values = new[] { new { id = (Guid?)null, label = "A", isActive = true, isDefault = false } } }));
        Assert.StartsWith("custom-shelf", custom.GetProperty("key").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync("/api/admin/dropdowns", new { name = "shelf", values = Array.Empty<object>() })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/admin/dropdowns/{custom.GetProperty("id").GetString()}")).StatusCode);
    }

    async Task Insert(Guid userId, DateTime inAt, bool late = false)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TorqdDb>();
        db.DayClock.Add(new DayClockEntry { UserId = userId, UserName = "T", InAt = inAt, WorkingLate = late });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Day_clock_is_unchanged_while_the_switch_is_off()
    {
        var c = await app.SetupAdminAsync();
        var me = await Json(await c.GetAsync("/api/me"));
        await Insert(me.GetProperty("id").GetGuid(), DateTime.UtcNow.AddHours(-30));
        var d = await Json(await c.GetAsync("/api/day"));
        Assert.NotEqual(JsonValueKind.Null, d.GetProperty("open").ValueKind);
        Assert.Equal(JsonValueKind.Null, d.GetProperty("autoEnd").ValueKind);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsync("/api/day/working-late", null)).StatusCode);
    }

    [Fact]
    public async Task Day_clock_closes_at_end_time_and_working_late_extends_to_the_cap()
    {
        var c = await app.SetupAdminAsync();
        var me = await Json(await c.GetAsync("/api/me"));
        var uid = me.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync("/api/admin/settings/dayClock", new { autoEnd = true, endTime = "16:00", hardCapMinutes = 240, warnMinutes = 15 })).StatusCode);

        // Clocked in 30 hours ago and never clocked out: closed at its end time, marked automatic.
        var old = DateTime.UtcNow.AddHours(-30);
        await Insert(uid, old);
        var d = await Json(await c.GetAsync("/api/day"));
        Assert.Equal(JsonValueKind.Null, d.GetProperty("open").ValueKind);
        var closed = d.GetProperty("entries").EnumerateArray().First();
        Assert.True(closed.GetProperty("autoClosed").GetBoolean());
        Assert.True(closed.GetProperty("outAt").GetDateTime() <= DateTime.UtcNow);
        Assert.True(closed.GetProperty("outAt").GetDateTime() > old);

        // Clocked in now: open, with an end time ahead, and Working late moves the close time out by the cap.
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync("/api/day/in", null)).StatusCode);
        d = await Json(await c.GetAsync("/api/day"));
        var ends = d.GetProperty("autoEnd");
        var endsAt = ends.GetProperty("endsAt").GetDateTime();
        Assert.Equal(endsAt, ends.GetProperty("closesAt").GetDateTime());
        Assert.True(endsAt > DateTime.UtcNow);
        var late = await Json(await c.PostAsync("/api/day/working-late", null));
        Assert.Equal(endsAt.AddMinutes(240), late.GetProperty("closesAt").GetDateTime());
        Assert.True((await Json(await c.GetAsync("/api/day"))).GetProperty("open").GetProperty("workingLate").GetBoolean());

        // Cap of 0 turns Working late off.
        await c.PutAsJsonAsync("/api/admin/settings/dayClock", new { hardCapMinutes = 0 });
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsync("/api/day/working-late", null)).StatusCode);
    }

    [Fact]
    public async Task Working_late_entry_closes_at_the_cap_not_the_end_time()
    {
        var c = await app.SetupAdminAsync();
        var uid = (await Json(await c.GetAsync("/api/me"))).GetProperty("id").GetGuid();
        await c.PutAsJsonAsync("/api/admin/settings/dayClock", new { autoEnd = true, endTime = "16:00", hardCapMinutes = 240 });
        var inAt = DateTime.UtcNow.AddHours(-10);
        await Insert(uid, inAt, late: true);
        var rule = new DayClockRules.Rule(true, new TimeOnly(16, 0), 240, 15);
        var expected = DayClockRules.EndFor(inAt, rule).AddMinutes(240);
        var d = await Json(await c.GetAsync("/api/day"));
        if (expected <= DateTime.UtcNow) Assert.Equal(expected, d.GetProperty("entries").EnumerateArray().First().GetProperty("outAt").GetDateTime());
        else Assert.Equal(JsonValueKind.Null, d.GetProperty("entries").EnumerateArray().First().GetProperty("outAt").ValueKind);
    }

    [Fact]
    public async Task Work_instruction_types_are_optional_and_kept()
    {
        var admin = await app.SetupAdminAsync();
        var form = new MultipartFormDataContent
        {
            { new StringContent("WI-T1"), "number" }, { new StringContent("T"), "title" }, { new StringContent("A"), "revision" },
            { new ByteArrayContent("wi"u8.ToArray()), "file", "WI-T1.docx" },
        };
        var id = (await Json(await admin.PostAsync("/api/eng/wi", form))).GetProperty("id").GetString();
        var w = await Json(await admin.GetAsync($"/api/eng/wi/{id}"));
        Assert.Equal(JsonValueKind.Null, w.GetProperty("instructionType").ValueKind);
        Assert.Equal(JsonValueKind.Null, w.GetProperty("documentType").ValueKind);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/eng/wi/{id}", new { number = "WI-T1", title = "T", productLineId = (Guid?)null, instructionType = "Inspection", documentType = " Drawing " })).StatusCode);
        w = await Json(await admin.GetAsync($"/api/eng/wi/{id}"));
        Assert.Equal("Inspection", w.GetProperty("instructionType").GetString());
        Assert.Equal("Drawing", w.GetProperty("documentType").GetString());
    }
}
