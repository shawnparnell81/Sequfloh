using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Torqd.Api.Planning;

namespace Torqd.Tests;

/// <summary>APQP, PPAP, PFMEA, control plans and their Excel workbooks.</summary>
[Collection("db")]
public class PlanningTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;
    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();
    static async Task<string> Error(HttpResponseMessage r) => (await Json(r)).GetProperty("error").GetString()!;

    async Task<Guid> PartAsync(HttpClient admin)
    {
        var line = Id(await Json(await admin.PostAsJsonAsync("/api/eng/lines", new { name = "Test Plan Line", isHidden = false })));
        return Id(await Json(await admin.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = "TEST-PLAN-1", description = "Test rotor", drawingNumber = "DWG-TEST-1", customer = (string?)null, notes = (string?)null })));
    }

    static object Line(string step, string mode, int s, int o, int d, string? action = null, string cls = "none") => new
    {
        processStep = step, failureMode = mode, effect = "Test effect", severity = s, classification = cls, cause = "Test cause", occurrence = o, detection = d, recommendedAction = action,
    };

    [Fact]
    public void Rules_action_priority_and_ppap_levels()
    {
        Assert.Equal("H", PlanningRules.ActionPriority(9, 5, 6));
        Assert.Equal("L", PlanningRules.ActionPriority(3, 2, 2));
        Assert.Equal("M", PlanningRules.ActionPriority(7, 4, 3));
        Assert.Single(PlanningRules.Required(1));
        Assert.Equal(18, PlanningRules.Required(3).Count);
        Assert.Equal(18, PlanningRules.Elements.Length);
        Assert.Equal("B", PlanningRules.NextRevision("A"));
        Assert.Equal("3", PlanningRules.NextRevision("2"));
    }

    [Fact]
    public async Task Full_flow_pfmea_control_plan_ppap_and_apqp_gates()
    {
        var admin = await app.SetupAdminAsync();
        var part = await PartAsync(admin);
        var apqp = Id(await Json(await admin.PostAsJsonAsync("/api/apqp", new { title = "Test launch", partId = part, leadName = "Test QE" })));
        foreach (var p in new[] { "Product design", "Process design" })
            Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/apqp/{apqp}/status", new { status = p })).StatusCode);
        Assert.Contains("released PFMEA", await Error(await admin.PostAsJsonAsync($"/api/apqp/{apqp}/status", new { status = "Validation" })));

        // PFMEA: scoring, CC on severity 9, release gate
        var pf = Id(await Json(await admin.PostAsJsonAsync("/api/pfmea", new { title = "Test rotor PFMEA", partId = part })));
        var hi = await Json(await admin.PostAsJsonAsync($"/api/pfmea/{pf}/lines", Line("OP20", "Thin wall", 9, 5, 6)));
        Assert.Equal(270, hi.GetProperty("rpn").GetInt32());
        Assert.Equal("H", hi.GetProperty("actionPriority").GetString());
        Assert.Equal("CC", hi.GetProperty("classification").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/pfmea/{pf}/lines", Line("OP30", "x", 11, 1, 1))).StatusCode);
        await admin.PostAsJsonAsync($"/api/pfmea/{pf}/status", new { status = "In review" });
        Assert.Contains("recommended action", await Error(await admin.PostAsJsonAsync($"/api/pfmea/{pf}/status", new { status = "Released" })));
        await admin.PostAsJsonAsync($"/api/pfmea/{pf}/status", new { status = "Draft" });
        await admin.PutAsJsonAsync($"/api/pfmea/{pf}/lines/{Id(hi)}", Line("OP20", "Thin wall", 9, 5, 6, "Test 100% thickness gauge"));
        await admin.PostAsJsonAsync($"/api/pfmea/{pf}/status", new { status = "In review" });
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/pfmea/{pf}/status", new { status = "Released" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/pfmea/{pf}/lines", Line("OP40", "x", 2, 2, 2))).StatusCode);

        // Control plan: must cover the CC line before release; the class is copied from the PFMEA line
        var cp = Id(await Json(await admin.PostAsJsonAsync("/api/control-plans", new { title = "Test rotor CP", partId = part, pfmeaId = pf, phase = "Production" })));
        var cpLine = new { operationNo = "20", processStep = "Turn", characteristic = "OD", specification = "320 ±0.2", measurementMethod = "Caliper", sampleSize = "5", frequency = "Hourly", reactionPlan = "Stop and contain" };
        await admin.PostAsJsonAsync($"/api/control-plans/{cp}/lines", cpLine);
        await admin.PostAsJsonAsync($"/api/control-plans/{cp}/status", new { status = "In review" });
        Assert.Contains("aren't covered", await Error(await admin.PostAsJsonAsync($"/api/control-plans/{cp}/status", new { status = "Released" })));
        await admin.PostAsJsonAsync($"/api/control-plans/{cp}/status", new { status = "Draft" });
        var covered = await Json(await admin.PostAsJsonAsync($"/api/control-plans/{cp}/lines", new { operationNo = "20", processStep = "Turn", characteristic = "Wall thickness", specification = ">= 26 mm", measurementMethod = "Gauge", sampleSize = "100%", frequency = "Each part", reactionPlan = "Scrap", pfmeaLineId = Id(hi) }));
        Assert.Equal("CC", covered.GetProperty("specialCharacteristic").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/control-plans/{cp}/lines", new { operationNo = "", processStep = "x", characteristic = "x", specification = "x", measurementMethod = "x", sampleSize = "x", frequency = "x", reactionPlan = "x" })).StatusCode);
        await admin.PostAsJsonAsync($"/api/control-plans/{cp}/status", new { status = "In review" });
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/control-plans/{cp}/status", new { status = "Released" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/apqp/{apqp}/status", new { status = "Validation" })).StatusCode);

        // Revise bumps the revision
        var rev = await Json(await admin.PostAsJsonAsync($"/api/control-plans/{cp}/status", new { status = "Draft", reason = "Test new gauge" }));
        Assert.Equal("B", rev.GetProperty("revision").GetString());

        // PPAP: level 3 needs all 18; approval needs planning.approve
        var ppap = Id(await Json(await admin.PostAsJsonAsync("/api/ppap", new { partId = part, level = 3, reason = "New part", customerName = "Test Distributor", elementsDone = new[] { "psw" } })));
        Assert.Contains("Level 3 still needs", await Error(await admin.PostAsJsonAsync($"/api/ppap/{ppap}/status", new { status = "Submitted" })));
        Assert.Contains("Validation is done when", await Error(await admin.PostAsJsonAsync($"/api/apqp/{apqp}/status", new { status = "Launch and feedback" })));
        await admin.PutAsJsonAsync($"/api/ppap/{ppap}", new { partId = part, level = 3, reason = "New part", elementsDone = PlanningRules.Elements.Select(e => e.Key).ToArray() });
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/ppap/{ppap}/status", new { status = "Submitted" })).StatusCode);

        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test planner", permissions = new[] { "planning.view", "planning.edit" } }));
        await admin.PostAsJsonAsync("/api/users", new { displayName = "Test Planner", email = "planner@example.test", isActive = true, roleIds = new[] { Id(role) }, mustChangePassword = false, password = "test-password-2" });
        var planner = app.Client();
        await planner.PostAsJsonAsync("/api/auth/login", new { email = "planner@example.test", password = "test-password-2" });
        Assert.Equal(HttpStatusCode.Forbidden, (await planner.PostAsJsonAsync($"/api/ppap/{ppap}/status", new { status = "Approved" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/ppap/{ppap}/status", new { status = "Approved" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/ppap/{ppap}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/apqp/{apqp}/status", new { status = "Launch and feedback" })).StatusCode);

        // Workbooks open in Excel form, are filled from the record, and their formulas calculate.
        var bytes = await admin.GetByteArrayAsync($"/api/ppap/{ppap}/workbook");
        using (var wb = new XLWorkbook(new MemoryStream(bytes)))
        {
            Assert.Equal(19, wb.Worksheets.Count);
            var cover = wb.Worksheet(1);
            Assert.Equal("TEST-PLAN-1", cover.Cell(4, 3).GetString());
            Assert.Equal("18 of 18", cover.Cell(29, 3).GetString());
            Assert.Equal("YES", cover.Cell(30, 3).GetString());
            var pfs = wb.Worksheet("06 Process FMEA");
            pfs.Cell(9, 5).Value = 9; pfs.Cell(9, 9).Value = 5; pfs.Cell(9, 11).Value = 6;
            Assert.Equal(270.0, pfs.Cell(9, 12).GetDouble());
            Assert.Equal("H", pfs.Cell(9, 13).GetString());
            Assert.True(wb.Worksheets.All(w => w.IsProtected));
        }
        using (var wb = new XLWorkbook(new MemoryStream(await admin.GetByteArrayAsync($"/api/pfmea/{pf}/workbook"))))
        {
            var s = wb.Worksheet("PFMEA");
            Assert.Equal("Thin wall", s.Cell(9, 3).GetString());
            Assert.Equal(270.0, s.Cell(9, 12).GetDouble());
            Assert.Equal("H", s.Cell(9, 13).GetString());
        }
        using (var wb = new XLWorkbook(new MemoryStream(await admin.GetByteArrayAsync($"/api/control-plans/{cp}/workbook"))))
            Assert.Equal("Wall thickness", wb.Worksheet("Control Plan").Cell(8, 5).GetString());
        foreach (var kind in new[] { "ppap", "apqp", "pfmea", "control-plan" })
        {
            var r = await admin.GetAsync($"/api/planning/templates/{kind}");
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            using var wb = new XLWorkbook(new MemoryStream(await r.Content.ReadAsByteArrayAsync()));
            Assert.True(wb.Worksheets.Count >= 1);
        }
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/apqp/{apqp}/workbook")).StatusCode);
    }

    [Fact]
    public async Task The_forms_open_in_the_app_and_a_saved_pfmea_keeps_its_revision()
    {
        var admin = await app.SetupAdminAsync();
        var part = await PartAsync(admin);
        foreach (var (path, sheet) in new[] { ("/api/apqp", "APQP Timing & Gates"), ("/api/ppap", "00 Cover & Index"), ("/api/pfmea", "PFMEA"), ("/api/control-plans", "Control Plan") })
        {
            var made = path switch
            {
                "/api/apqp" => await admin.PostAsJsonAsync(path, new { title = "Test form", partId = part }),
                "/api/ppap" => await admin.PostAsJsonAsync(path, new { partId = part, level = 3, reason = "New part" }),
                "/api/control-plans" => await admin.PostAsJsonAsync(path, new { title = "Test form", partId = part, phase = "Production" }),
                _ => await admin.PostAsJsonAsync(path, new { title = "Test form", partId = part }),
            };
            Assert.Equal(HttpStatusCode.Created, made.StatusCode);
            var opened = await Json(await admin.GetAsync($"{path}/{Id(await Json(made))}/sheet"));
            Assert.Contains(opened.GetProperty("sheets").EnumerateArray(), s => s.GetProperty("name").GetString() == sheet);
            Assert.True(opened.GetProperty("editable").GetBoolean());
        }

        var pf = Id(await Json(await admin.PostAsJsonAsync("/api/pfmea", new { title = "Test scored form", partId = part })));
        var before = await Json(await admin.GetAsync($"/api/pfmea/{pf}"));
        var openedPf = await Json(await admin.GetAsync($"/api/pfmea/{pf}/sheet"));
        var grid = openedPf.GetProperty("sheets").EnumerateArray().First(s => s.GetProperty("name").GetString() == "PFMEA");
        var row = grid.GetProperty("gridFirst").GetInt32();
        var save = await admin.PutAsJsonAsync($"/api/pfmea/{pf}/sheet", new
        {
            save = true, updatedAt = openedPf.GetProperty("updatedAt").GetString(),
            grids = new[] { new { sheet = "PFMEA", rows = grid.GetProperty("gridLast").GetInt32() - row + 1 } },
            inputs = new object[]
            {
                new { sheet = "PFMEA", row, col = 1, value = "OP10" }, new { sheet = "PFMEA", row, col = 3, value = "Thin wall" },
                new { sheet = "PFMEA", row, col = 4, value = "Leak" }, new { sheet = "PFMEA", row, col = 5, value = "9" },
                new { sheet = "PFMEA", row, col = 7, value = "Tool wear" }, new { sheet = "PFMEA", row, col = 9, value = "4" },
                new { sheet = "PFMEA", row, col = 11, value = "3" }, new { sheet = "PFMEA", row, col = 14, value = "Gauge the wall" },
            },
        });
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        var after = await Json(await admin.GetAsync($"/api/pfmea/{pf}"));
        Assert.Equal(before.GetProperty("pfmea").GetProperty("revision").GetString(), after.GetProperty("pfmea").GetProperty("revision").GetString());
        var line = Assert.Single(after.GetProperty("lines").EnumerateArray());
        Assert.Equal(108, line.GetProperty("rpn").GetInt32());
        Assert.Equal("H", line.GetProperty("actionPriority").GetString());
        Assert.Equal("none", line.GetProperty("classification").GetString());
        using (var wb = new XLWorkbook(new MemoryStream(await admin.GetByteArrayAsync($"/api/pfmea/{pf}/workbook"))))
        {
            Assert.Equal("Thin wall", wb.Worksheet("PFMEA").Cell(row, 3).GetString());
            Assert.Equal(108d, wb.Worksheet("PFMEA").Cell(row, 12).GetDouble());
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/pfmea/{pf}/save-copy", new { fileName = "bad:name" })).StatusCode);
    }
}
