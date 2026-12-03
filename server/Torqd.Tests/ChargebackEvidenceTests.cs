using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using Torqd.Api.Domain;
using Torqd.Api.Projects;
using Torqd.Api.Work;

namespace Torqd.Tests;

public class TesterFileParsingTests
{
    static byte[] Csv(string s) => Encoding.UTF8.GetBytes(s);

    [Fact]
    public void A_csv_counts_tested_passed_and_failed_from_the_result_column()
    {
        var r = TesterFiles.Parse(Csv("Serial,Result,Torque\n1,PASS,10.5\n2,fail,11\n3,Pass,12\n4,,13\n5,OK,9.5\n"), "run.csv", new(null, null, ["Torque"], null, null));
        Assert.Equal(4, r.Tested);   // the row with no result isn't a tested part
        Assert.Equal(3, r.Passed);
        Assert.Equal(1, r.Failed);
        var kv = Assert.Single(r.KeyValues);
        Assert.Equal((9.5m, 13m, 5), (kv.Min, kv.Max, kv.Count));
    }

    [Fact]
    public void Semicolon_files_and_remembered_columns_and_pass_words_work()
    {
        var r = TesterFiles.Parse(Csv("Unit;Verdict2;Day\n1;GO;2026-11-02\n2;NOGO;2026-11-02\n"), "run.csv", new("Verdict2", ["go"], null, null, "Day"));
        Assert.Equal((2, 1, 1), (r.Tested, r.Passed, r.Failed));
        Assert.Equal(new DateOnly(2026, 11, 2), r.TestDate);
    }

    [Fact]
    public void Nothing_is_guessed_when_there_is_no_result_column_or_the_file_is_not_a_table()
    {
        Assert.Null(TesterFiles.Parse(Csv("Serial,Torque\n1,5\n"), "run.csv", new(null, null, null, null, null)).Tested);
        Assert.Null(TesterFiles.Parse(Csv("PASS"), "report.pdf", new(null, null, null, null, null)).Tested);
        Assert.Null(TesterFiles.Parse(Csv("Serial,Result\n1,PASS\n"), "run.csv", new("Missing", null, null, null, null)).Tested);
    }

    [Fact]
    public void An_xlsx_is_read_like_a_csv()
    {
        using var wb = new XLWorkbook(); var ws = wb.AddWorksheet("T");
        ws.Cell(1, 1).Value = "Part"; ws.Cell(1, 2).Value = "Pass/Fail";
        ws.Cell(2, 1).Value = "A"; ws.Cell(2, 2).Value = "PASS"; ws.Cell(3, 1).Value = "B"; ws.Cell(3, 2).Value = "FAIL";
        var ms = new MemoryStream(); wb.SaveAs(ms);
        var r = TesterFiles.Parse(ms.ToArray(), "t.xlsx", new(null, null, null, null, null));
        Assert.Equal((2, 1, 1), (r.Tested, r.Passed, r.Failed));
    }
}

public class TimeEventTests
{
    static readonly DateTime T0 = new(2026, 11, 2, 13, 0, 0, DateTimeKind.Utc);
    static readonly Guid U = Guid.NewGuid(); static readonly Guid Wo = Guid.NewGuid();

    [Fact]
    public void Break_and_lunch_read_as_pause_and_resume_not_stop_and_start()
    {
        var entries = new List<TimeEntry>
        {
            new() { UserId = U, UserName = "Test Tech", WorkOrderId = Wo, StartedAt = T0, EndedAt = T0.AddHours(2) },
            new() { UserId = U, UserName = "Test Tech", Source = "pause", Activity = "Lunch", ResumeWorkOrderId = Wo, StartedAt = T0.AddHours(2), EndedAt = T0.AddHours(2.5) },
            new() { UserId = U, UserName = "Test Tech", WorkOrderId = Wo, StartedAt = T0.AddHours(2.5).AddSeconds(1), EndedAt = T0.AddHours(4) },
            new() { UserId = Guid.NewGuid(), UserName = "Test Other", WorkOrderId = Wo, StartedAt = T0.AddHours(1), EndedAt = T0.AddHours(3), Source = "manual" },
        };
        var ev = ChargebackEvidence.TimeEvents(entries, _ => "WO-T-1");
        Assert.Equal(["Clocked on job", "Clocked on job (added after the fact)", "Paused for lunch", "Clocked back on job", "Clocked off job (added after the fact)", "Clocked off job"], ev.Select(e => e.Event));
    }

    [Fact]
    public void A_pause_that_ends_with_the_order_closed_shows_when_it_ended()
    {
        var entries = new List<TimeEntry>
        {
            new() { UserId = U, UserName = "Test Tech", WorkOrderId = Wo, StartedAt = T0, EndedAt = T0.AddHours(1) },
            new() { UserId = U, UserName = "Test Tech", Source = "pause", Activity = "Break", ResumeWorkOrderId = Wo, StartedAt = T0.AddHours(1), EndedAt = T0.AddHours(1.2) },
        };
        Assert.Equal(["Clocked on job", "Paused for break", "Pause ended"], ChargebackEvidence.TimeEvents(entries, _ => "WO").Select(e => e.Event));
    }
}

[Collection("db")]
public class ChargebackEvidenceTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;
    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    static readonly DateTime Day = new(2026, 11, 2, 13, 0, 0, DateTimeKind.Utc);

    static MultipartFormDataContent Upload(string name, byte[] bytes, params (string, string)[] extra)
    {
        var m = new MultipartFormDataContent { { new ByteArrayContent(bytes), "file", name } };
        foreach (var (k, v) in extra) m.Add(new StringContent(v), k);
        return m;
    }

    [Fact]
    public async Task The_chargeback_shows_test_results_photos_attachments_8D_findings_and_the_time_log()
    {
        var c = await app.SetupAdminAsync();
        var type = (await Json(await c.PostAsJsonAsync("/api/wo-types", new { name = "Test Std", prefix = "TS", kind = "standard", color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();
        var wo = (await Json(await c.PostAsJsonAsync("/api/wo", new { typeId = type, title = "Test repair", quantity = 40, signOffRequired = false, include8D = true }))).GetProperty("id").GetGuid();

        // New findings fields are blank by default and keep the old Findings text.
        var d0 = await Json(await c.GetAsync($"/api/wo/{wo}"));
        Assert.Equal(JsonValueKind.Null, d0.GetProperty("dateDiscovered").ValueKind);
        Assert.Equal(JsonValueKind.Null, d0.GetProperty("purchaseOrder").ValueKind);
        var put = await c.PutAsJsonAsync($"/api/wo/{wo}", new
        {
            title = "Test repair", quantity = 40, signOffRequired = false, priority = "Normal", findings = "Test cracked housings", include8D = true,
            found = new { dateDiscovered = "2026-10-30", discoveredBy = "Test Inspector", purchaseOrder = "PO-TEST-9", qtyAffected = 12, warrantyClaim = "WC-TEST-1", recallNumber = "RC-TEST-2", repairMethod = "Test re-seal" },
        });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var d1 = await Json(await c.GetAsync($"/api/wo/{wo}"));
        Assert.Equal("2026-10-30", d1.GetProperty("dateDiscovered").GetString());
        Assert.Equal("Test cracked housings", d1.GetProperty("findings").GetString());
        // An older client that doesn't send the new fields leaves them alone.
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/wo/{wo}", new { title = "Test repair", quantity = 40, signOffRequired = false, priority = "Normal", findings = "Test cracked housings", include8D = true })).StatusCode);
        Assert.Equal("PO-TEST-9", (await Json(await c.GetAsync($"/api/wo/{wo}"))).GetProperty("purchaseOrder").GetString());

        // Tester file: counts are read; a bad extension is refused; remembered columns re-read the file.
        var csv = Encoding.UTF8.GetBytes("Serial,Outcome\n1,PASS\n2,PASS\n3,FAIL\n");
        var up = await Json(await c.PostAsync($"/api/wo/{wo}/tester-files", Upload("test-run.csv", csv, ("batch", "Test batch 7"))));
        Assert.Equal("created", up.GetProperty("results")[0].GetProperty("outcome").GetString());
        Assert.Equal("rejected", (await Json(await c.PostAsync($"/api/wo/{wo}/tester-files", Upload("test-run.exe", csv)))).GetProperty("results")[0].GetProperty("outcome").GetString());
        var tf = await Json(await c.GetAsync($"/api/wo/{wo}/tester-files"));
        var t0 = tf.GetProperty("files")[0];
        Assert.Equal((3, 2, 1), (t0.GetProperty("tested").GetInt32(), t0.GetProperty("passed").GetInt32(), t0.GetProperty("failed").GetInt32()));
        Assert.Equal("Test batch 7", t0.GetProperty("batch").GetString());
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/wo/{wo}/test-columns", new { resultColumn = "Outcome", passValues = "FAIL", valueColumns = "", batchColumn = "", dateColumn = "" })).StatusCode);
        Assert.Equal(1, (await Json(await c.GetAsync($"/api/wo/{wo}/tester-files"))).GetProperty("files")[0].GetProperty("passed").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/wo/{wo}/test-columns", new { resultColumn = "", passValues = "", valueColumns = "", batchColumn = "", dateColumn = "" })).StatusCode);

        // Photos, an attachment and an 8D file go on the order as ordinary files.
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");
        var form = new MultipartFormDataContent { { new ByteArrayContent(png), "file", "test-photo.png" }, { new ByteArrayContent("x"u8.ToArray()), "file", "test-notes.txt" }, { new ByteArrayContent("y"u8.ToArray()), "file", "Test 8D Report.pdf" } };
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/wo/{wo}/files", form)).StatusCode);

        // Time: a technician session.
        Assert.Equal(HttpStatusCode.Created, (await c.PostAsJsonAsync("/api/time/entries", new { workOrderId = wo, activity = (string?)null, startedAt = Day, endedAt = Day.AddHours(2), note = (string?)null })).StatusCode);

        var sections = new[] { "details", "job", "findings", "timelog", "tests", "attachments", "photos", "bytech" };
        var made = await c.PostAsJsonAsync("/api/chargebacks", new { title = "Test evidence chargeback", scope = "wo", includeProjectTime = false, links = new[] { new { workOrderId = wo, excluded = false } }, supplier = "Test Supplier Co", sections });
        Assert.Equal(HttpStatusCode.Created, made.StatusCode);
        var id = (await Json(made)).GetProperty("id").GetGuid();
        var r = await Json(await c.GetAsync($"/api/chargebacks/{id}"));

        var o = r.GetProperty("orders")[0];
        Assert.Equal("Test re-seal", o.GetProperty("found").GetProperty("repairMethod").GetString());
        Assert.Equal(12, o.GetProperty("found").GetProperty("qtyAffected").GetInt32());
        Assert.Equal("Test cracked housings", o.GetProperty("findings").GetString());
        var tests = r.GetProperty("tests");
        Assert.Equal((3, 2, 1), (tests.GetProperty("tested").GetInt32(), tests.GetProperty("passed").GetInt32(), tests.GetProperty("failed").GetInt32()));
        Assert.Single(r.GetProperty("photos").EnumerateArray());
        Assert.Equal("test-notes.txt", Assert.Single(r.GetProperty("attachments").EnumerateArray()).GetProperty("name").GetString()); // not the tester file, photo or 8D file
        var eight = Assert.Single(r.GetProperty("eightD").EnumerateArray());
        Assert.Equal("Test 8D Report.pdf", eight.GetProperty("name").GetString());
        var events = r.GetProperty("timeEvents").EnumerateArray().Select(e => e.GetProperty("event").GetString()).ToList();
        Assert.Equal(["Clocked on job (added after the fact)", "Clocked off job (added after the fact)"], events); // typed in, not clocked
        Assert.Equal(2m, r.GetProperty("totalHours").GetDecimal()); // total job rules unchanged

        // The file link serves a linked order's file, and nothing else.
        var photoId = r.GetProperty("photos")[0].GetProperty("fileId").GetGuid();
        var img = await c.GetAsync($"/api/chargebacks/{id}/files/{photoId}?inline=true");
        Assert.Equal(HttpStatusCode.OK, img.StatusCode);
        Assert.Equal(png, await img.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/chargebacks/{id}/files/{Guid.NewGuid()}")).StatusCode);

        // Excel carries the same sections.
        var xlsx = await c.GetAsync($"/api/chargebacks/{id}/export");
        Assert.Equal(HttpStatusCode.OK, xlsx.StatusCode);
        using var wb = new XLWorkbook(await xlsx.Content.ReadAsStreamAsync());
        var cells = wb.Worksheet(1).CellsUsed().Select(x => x.GetString()).ToList();
        foreach (var want in new[] { "Test results", "Photos and evidence", "Attachments", "8D Report", "Detailed time log", "Test-notes.txt".ToLowerInvariant(), "PO-TEST-9", "Test re-seal", "Test batch 7", "Clocked on job" })
            Assert.Contains(cells, x => x.Contains(want, StringComparison.OrdinalIgnoreCase));

        // Deleting the tester file from the order removes its result from the report.
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/wo/{wo}/tester-files/{t0.GetProperty("id").GetGuid()}")).StatusCode);
        Assert.Equal(0, (await Json(await c.GetAsync($"/api/chargebacks/{id}"))).GetProperty("tests").GetProperty("files").GetArrayLength());
    }
}
