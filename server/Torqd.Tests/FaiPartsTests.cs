using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Work;

namespace Torqd.Tests;

public class FaiPartsCollapseTests
{
    static WaterRow Row(string item, string status, DateOnly? date, string? line = "Test Pumps") => new(item, line, date, status);

    [Fact]
    public void Not_received_rows_win_and_mixed_status_picks_in_transit()
    {
        var day1 = new DateOnly(2026, 4, 1);
        var day2 = new DateOnly(2026, 4, 10);
        var day3 = new DateOnly(2026, 5, 1);
        var parts = FaiPartList.Collapse(
        [
            Row("SYN-MIX", FaiPartStatus.ToBeShipped, day2, "Test Shocks"),
            Row("SYN-MIX", FaiPartStatus.Received, day1, "Test Received Line"),
            Row("SYN-MIX", FaiPartStatus.InTransit, day3, "Test Pumps"),
            Row("SYN-SHIP", FaiPartStatus.ToBeShipped, day2),
            Row("SYN-SHIP", FaiPartStatus.Received, day1),
            Row("SYN-RECV", FaiPartStatus.Received, day1),
            Row("SYN-RECV", FaiPartStatus.Received, null),
            Row("SYN-RECV", FaiPartStatus.Received, day3),
            Row("SYN-BLANK", FaiPartStatus.InTransit, null, null),
            Row("SYN-BLANK", FaiPartStatus.ToBeShipped, null, "Test Pumps"),
            Row("SYN-ONE", FaiPartStatus.ToBeShipped, null),
        ]);

        var mix = Assert.Single(parts, p => p.PartNumber == "SYN-MIX");
        Assert.Equal(FaiPartStatus.InTransit, mix.Status);
        Assert.Equal(day2, mix.EstimatedArrival);
        Assert.Equal("Test Shocks", mix.ProductLine);

        var ship = Assert.Single(parts, p => p.PartNumber == "SYN-SHIP");
        Assert.Equal(FaiPartStatus.ToBeShipped, ship.Status);
        Assert.Equal(day2, ship.EstimatedArrival);

        var recv = Assert.Single(parts, p => p.PartNumber == "SYN-RECV");
        Assert.Equal(FaiPartStatus.Received, recv.Status);
        Assert.Equal(day3, recv.EstimatedArrival);

        var blank = Assert.Single(parts, p => p.PartNumber == "SYN-BLANK");
        Assert.Equal(FaiPartStatus.InTransit, blank.Status);
        Assert.Null(blank.EstimatedArrival);
        Assert.Equal("Test Pumps", blank.ProductLine);

        Assert.Null(Assert.Single(parts, p => p.PartNumber == "SYN-ONE").EstimatedArrival);
        Assert.Equal(5, parts.Count);
    }

    [Fact]
    public void The_workbook_skips_samples_blank_parts_and_unknown_status_and_reads_excel_dates()
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet(FaiPartList.SheetName);
        string[] headers = ["Shipment Number", "Expected Delivery Date", "Status", "Product Line", "Item", "Qty Expected", "Receiving Location", "WMS Container Status", "Manifest Number", "Container Number", "ARRIVALATDMA", "Key Application", "VIO"];
        for (var i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];

        void Put(int row, string item, string status, string line, string container)
        {
            ws.Cell(row, 1).Value = "SHIP-" + row;
            ws.Cell(row, 3).Value = status;
            ws.Cell(row, 4).Value = line;
            ws.Cell(row, 5).Value = item;
            ws.Cell(row, 6).Value = 1;
            ws.Cell(row, 10).Value = container;
        }

        Put(2, " SYN-DATE ", FaiPartStatus.InTransit, " Test Pumps ", "CONT-1");
        ws.Cell(2, 2).Value = new DateTime(2026, 4, 1);

        Put(3, "SYN-SERIAL", FaiPartStatus.ToBeShipped, "Test Shocks", "CONT-2");
        ws.Cell(3, 2).Value = new DateTime(2026, 4, 8).ToOADate();
        ws.Cell(3, 2).Style.NumberFormat.NumberFormatId = 14;

        Put(4, "SYN-NODATE", FaiPartStatus.Received, "Test Pumps", "CONT-3");

        Put(5, "SYN-BARE", FaiPartStatus.InTransit, "Test Pumps", "CONT-4");
        ws.Cell(5, 2).Value = 12;

        Put(6, "SYN-SAMPLE", FaiPartStatus.Received, "Test Pumps", FaiPartList.SampleContainer);
        Put(7, "", FaiPartStatus.InTransit, "Test Pumps", "CONT-5");
        Put(8, "SYN-ODD", "On Hold", "Test Pumps", "CONT-6");
        Put(9, "SYN-DATE", FaiPartStatus.Received, "Test Other", "CONT-7");
        ws.Cell(9, 2).Value = new DateTime(2026, 6, 1);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        var (rows, error) = FaiPartList.Read(ms);
        Assert.Null(error);
        Assert.DoesNotContain(rows!, r => r.Item == "SYN-SAMPLE" || r.Item == "SYN-ODD" || r.Item.Length == 0);
        var collapsed = FaiPartList.Collapse(rows!);
        var dated = Assert.Single(collapsed, p => p.PartNumber == "SYN-DATE");
        Assert.Equal(FaiPartStatus.InTransit, dated.Status);
        Assert.Equal(new DateOnly(2026, 4, 1), dated.EstimatedArrival);
        Assert.Equal("Test Pumps", dated.ProductLine);
        Assert.Equal(new DateOnly(2026, 4, 8), Assert.Single(collapsed, p => p.PartNumber == "SYN-SERIAL").EstimatedArrival);
        Assert.Null(Assert.Single(collapsed, p => p.PartNumber == "SYN-NODATE").EstimatedArrival);
        Assert.Null(Assert.Single(collapsed, p => p.PartNumber == "SYN-BARE").EstimatedArrival);

        using var bad = new XLWorkbook();
        bad.AddWorksheet("SomethingElse");
        using var badMs = new MemoryStream();
        bad.SaveAs(badMs);
        badMs.Position = 0;
        var (none, badError) = FaiPartList.Read(badMs);
        Assert.Null(none);
        Assert.Equal(FaiPartList.NotAReport, badError);
    }
}

[Collection("db")]
public class FaiPartsTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    async Task<HttpClient> UserWith(HttpClient admin, string email, params string[] perms)
    {
        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test " + email, permissions = perms }));
        (await admin.PostAsJsonAsync("/api/users", new { displayName = "Test " + email, email, isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" })).EnsureSuccessStatusCode();
        var c = app.Client();
        (await c.PostAsJsonAsync("/api/auth/login", new { email, password = "test-password-2" })).EnsureSuccessStatusCode();
        return c;
    }

    static async Task<Guid> Type(HttpClient c, string name, string prefix, string kind)
    {
        var r = await c.PostAsJsonAsync("/api/wo-types", new { name, prefix, kind, color = "orange", isActive = true, nextNumber = 1 });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    static async Task<Guid> Part(HttpClient c, Guid line, string number) =>
        (await Json(await c.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = number, description = "Test" }))).GetProperty("id").GetGuid();

    static async Task<Guid> Order(HttpClient c, Guid typeId, Guid? partId, string title)
    {
        var r = await c.PostAsJsonAsync("/api/wo", new { typeId, title, partId, signOffRequired = false });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    static async Task<JsonElement[]> List(HttpClient c) => [.. (await Json(await c.GetAsync("/api/fai/parts"))).EnumerateArray()];

    static JsonElement Find(JsonElement[] rows, string number) => Assert.Single(rows, r => r.GetProperty("partNumber").GetString() == number);

    async Task<FaiPart> Stored(string number)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TorqdDb>();
        return await db.FaiParts.SingleAsync(p => p.PartNumber == number);
    }

    static byte[] Book(params (string item, DateTime? date, string status, string line, string container)[] rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet(FaiPartList.SheetName);
        string[] headers = ["Shipment Number", "Expected Delivery Date", "Status", "Product Line", "Item", "Qty Expected", "Receiving Location", "WMS Container Status", "Manifest Number", "Container Number", "ARRIVALATDMA", "Key Application", "VIO"];
        for (var i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
        for (var i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            var r = i + 2;
            ws.Cell(r, 1).Value = "SHIP-" + r;
            if (row.date is { } d) ws.Cell(r, 2).Value = d;
            ws.Cell(r, 3).Value = row.status;
            ws.Cell(r, 4).Value = row.line;
            ws.Cell(r, 5).Value = row.item;
            ws.Cell(r, 6).Value = 1;
            ws.Cell(r, 10).Value = row.container;
        }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    static Task<HttpResponseMessage> Import(HttpClient c, byte[] bytes, string name = "on-the-water.xlsx")
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(bytes), "file", name } };
        return c.PostAsync("/api/fai/parts/import", form);
    }

    [Fact]
    public async Task Import_adds_new_parts_updates_open_ones_and_leaves_the_rest()
    {
        var c = await app.SetupAdminAsync();
        var first = Book(
            ("SYN-1", new DateTime(2026, 4, 10), FaiPartStatus.ToBeShipped, "Test Shocks", "CONT-A"),
            ("SYN-1", new DateTime(2026, 4, 2), FaiPartStatus.InTransit, "Test Pumps", "CONT-B"),
            ("SYN-1", new DateTime(2026, 3, 1), FaiPartStatus.Received, "Test Other", "CONT-C"),
            ("SYN-2", new DateTime(2026, 3, 1), FaiPartStatus.Received, "Test Pumps", "CONT-D"),
            ("SYN-2", new DateTime(2026, 3, 20), FaiPartStatus.Received, "Test Pumps", "CONT-E"),
            ("SYN-3", null, FaiPartStatus.ToBeShipped, "Test Pumps", "CONT-F"),
            ("SYN-5", new DateTime(2026, 4, 4), FaiPartStatus.InTransit, "Test Pumps", "CONT-G"),
            ("SYN-SAMPLE", new DateTime(2026, 4, 4), FaiPartStatus.Received, "Test Pumps", FaiPartList.SampleContainer));
        var imported = await Json(await Import(c, first));
        Assert.Equal(4, imported.GetProperty("added").GetInt32());
        Assert.Equal(0, imported.GetProperty("updated").GetInt32());
        Assert.Equal(0, imported.GetProperty("skipped").GetInt32());

        var rows = await List(c);
        Assert.Equal(4, rows.Length);
        Assert.DoesNotContain(rows, r => r.GetProperty("partNumber").GetString() == "SYN-SAMPLE");
        var one = Find(rows, "SYN-1");
        Assert.Equal(FaiPartStatus.InTransit, one.GetProperty("status").GetString());
        Assert.Equal("2026-04-02", one.GetProperty("estimatedArrival").GetString());
        Assert.Equal("Test Pumps", one.GetProperty("productLine").GetString());
        Assert.Equal(JsonValueKind.Null, one.GetProperty("faiDueDate").ValueKind);
        Assert.Equal("2026-03-20", Find(rows, "SYN-2").GetProperty("estimatedArrival").GetString());
        Assert.Equal(JsonValueKind.Null, Find(rows, "SYN-3").GetProperty("estimatedArrival").ValueKind);

        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/fai/parts/{one.GetProperty("id").GetGuid()}", new { status = FaiPartStatus.InTransit, faiDueDate = "2026-05-01" })).StatusCode);
        var line = (await Json(await c.PostAsJsonAsync("/api/eng/lines", new { name = "Test Line", isHidden = false }))).GetProperty("id").GetGuid();
        var fai = await Type(c, "Test FAI", "TF", "fai");
        var part2 = await Part(c, line, "SYN-2");
        var wo2 = await Order(c, fai, part2, "Test FAI for SYN-2");
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/fai/parts/{Find(await List(c), "SYN-3").GetProperty("id").GetGuid()}", new { status = FaiPartStatus.Completed, faiDueDate = (string?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await c.PostAsJsonAsync("/api/fai/parts", new { partNumber = "SYN-HOLD", productLine = "Test Hold", estimatedArrival = "2026-06-01", faiDueDate = "2026-06-15", status = FaiPartStatus.AwaitingOrder })).StatusCode);

        var second = Book(
            ("SYN-1", new DateTime(2026, 4, 20), FaiPartStatus.Received, "Test Changed", "CONT-H"),
            ("SYN-2", new DateTime(2026, 4, 21), FaiPartStatus.Received, "Test Changed", "CONT-I"),
            ("SYN-3", new DateTime(2026, 4, 22), FaiPartStatus.InTransit, "Test Changed", "CONT-J"),
            ("SYN-4", new DateTime(2026, 4, 23), FaiPartStatus.ToBeShipped, "Test New", "CONT-K"),
            ("SYN-SAMPLE", null, FaiPartStatus.Received, "Test Pumps", FaiPartList.SampleContainer));
        imported = await Json(await Import(c, second));
        Assert.Equal(1, imported.GetProperty("added").GetInt32());
        Assert.Equal(1, imported.GetProperty("updated").GetInt32());
        Assert.Equal(2, imported.GetProperty("skipped").GetInt32());

        rows = await List(c);
        Assert.Equal(5, rows.Length);
        Assert.DoesNotContain(rows, r => r.GetProperty("partNumber").GetString() == "SYN-3");
        one = Find(rows, "SYN-1");
        Assert.Equal(FaiPartStatus.Received, one.GetProperty("status").GetString());
        Assert.Equal("2026-04-20", one.GetProperty("estimatedArrival").GetString());
        Assert.Equal("2026-05-01", one.GetProperty("faiDueDate").GetString());
        Assert.Equal("Test Pumps", one.GetProperty("productLine").GetString());
        var two = Find(rows, "SYN-2");
        Assert.Equal(FaiPartStatus.InWork, two.GetProperty("status").GetString());
        Assert.Equal("2026-03-20", two.GetProperty("estimatedArrival").GetString());
        Assert.Equal(wo2, two.GetProperty("workOrderId").GetGuid());
        Assert.False(string.IsNullOrEmpty(two.GetProperty("workOrderNumber").GetString()));
        Assert.Equal(FaiPartStatus.InTransit, Find(rows, "SYN-5").GetProperty("status").GetString());
        Assert.Equal(FaiPartStatus.AwaitingOrder, Find(rows, "SYN-HOLD").GetProperty("status").GetString());
        Assert.Equal(FaiPartStatus.ToBeShipped, Find(rows, "SYN-4").GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, Find(rows, "SYN-4").GetProperty("faiDueDate").ValueKind);

        var kept = await Stored("SYN-3");
        Assert.Equal(FaiPartStatus.Completed, kept.Status);
        Assert.Null(kept.EstimatedArrival);
        Assert.Equal("Test Pumps", kept.ProductLine);

        using var wrong = new XLWorkbook();
        wrong.AddWorksheet("NotTheReport");
        using var ms = new MemoryStream();
        wrong.SaveAs(ms);
        Assert.Equal(HttpStatusCode.BadRequest, (await Import(c, ms.ToArray(), "wrong.xlsx")).StatusCode);
        Assert.Equal(5, (await List(c)).Length);
    }

    [Fact]
    public async Task A_person_who_can_open_FAI_can_add_and_edit_and_completed_rows_stay_stored()
    {
        var admin = await app.SetupAdminAsync();
        var anon = app.Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/fai/parts")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/fai/parts", new { partNumber = "SYN-NO", status = FaiPartStatus.Received })).StatusCode);
        var viewer = await UserWith(admin, "viewer@example.test", "time.log");

        var made = await viewer.PostAsJsonAsync("/api/fai/parts", new { partNumber = "  SYN-HAND  ", productLine = " Test Pumps ", estimatedArrival = "2026-04-01", faiDueDate = (string?)null, status = FaiPartStatus.Received });
        Assert.Equal(HttpStatusCode.Created, made.StatusCode);
        var row = Find(await List(viewer), "SYN-HAND");
        Assert.Equal("Test Pumps", row.GetProperty("productLine").GetString());
        Assert.Equal("2026-04-01", row.GetProperty("estimatedArrival").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("faiDueDate").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("workOrderNumber").ValueKind);

        var id = row.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await viewer.PutAsJsonAsync($"/api/fai/parts/{id}", new { status = FaiPartStatus.AwaitingOrder, faiDueDate = "2026-07-04" })).StatusCode);
        row = Find(await List(viewer), "SYN-HAND");
        Assert.Equal(FaiPartStatus.AwaitingOrder, row.GetProperty("status").GetString());
        Assert.Equal("2026-07-04", row.GetProperty("faiDueDate").GetString());

        Assert.Equal(HttpStatusCode.OK, (await viewer.PutAsJsonAsync($"/api/fai/parts/{id}", new { status = FaiPartStatus.Completed, faiDueDate = "2026-07-04" })).StatusCode);
        Assert.Empty(await List(viewer));
        var stored = await Stored("SYN-HAND");
        Assert.Equal(FaiPartStatus.Completed, stored.Status);
        Assert.Equal(new DateOnly(2026, 7, 4), stored.FaiDueDate);

        Assert.Equal(HttpStatusCode.BadRequest, (await viewer.PostAsJsonAsync("/api/fai/parts", new { partNumber = " ", status = FaiPartStatus.Received })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await viewer.PostAsJsonAsync("/api/fai/parts", new { partNumber = "SYN-BAD", status = "Maybe" })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await Import(viewer, Book(("SYN-VIEW", new DateTime(2026, 8, 1), FaiPartStatus.InTransit, "Test Pumps", "CONT-1")))).StatusCode);
        Assert.Equal(FaiPartStatus.InTransit, Find(await List(viewer), "SYN-VIEW").GetProperty("status").GetString());

        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/api/admin/imports", new { enabled = false })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync("/api/fai/parts/import", new MultipartFormDataContent())).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await viewer.PostAsJsonAsync("/api/fai/parts", new { partNumber = "SYN-STILL", status = FaiPartStatus.ToBeShipped })).StatusCode);
        Assert.Equal("SYN-STILL", Find(await List(viewer), "SYN-STILL").GetProperty("partNumber").GetString());
    }

    [Fact]
    public async Task An_FAI_work_order_links_on_every_create_path_and_completes_only_when_closed()
    {
        var c = await app.SetupAdminAsync();
        var line = (await Json(await c.PostAsJsonAsync("/api/eng/lines", new { name = "Test Line", isHidden = false }))).GetProperty("id").GetGuid();
        var fai = await Type(c, "Test FAI", "TF", "fai");
        var standard = await Type(c, "Test Rework", "TW", "standard");

        async Task Add(string number, string status = FaiPartStatus.Received) =>
            Assert.Equal(HttpStatusCode.Created, (await c.PostAsJsonAsync("/api/fai/parts", new { partNumber = number, productLine = "Test Pumps", status })).StatusCode);

        await Add("SYN-LINK");
        await Add("SYN-Case");
        await Add("SYN-STD");
        await Add("SYN-REV");
        await Add("SYN-NO");
        await Add("SYN-KEEP");
        await Add("SYN-IR");
        var linkPart = await Part(c, line, "SYN-LINK");
        var casePart = await Part(c, line, "SYN-case");
        var stdPart = await Part(c, line, "SYN-STD");
        var revPart = await Part(c, line, "SYN-REV");
        var noPart = await Part(c, line, "SYN-NO");
        var keepPart = await Part(c, line, "SYN-KEEP");
        var irPart = await Part(c, line, "SYN-IR");
        var latePart = await Part(c, line, "SYN-LATE");

        var linked = await Order(c, fai, linkPart, "Test link");
        var linkRow = Find(await List(c), "SYN-LINK");
        Assert.Equal(FaiPartStatus.InWork, linkRow.GetProperty("status").GetString());
        Assert.Equal(linked, linkRow.GetProperty("workOrderId").GetGuid());
        var number = linkRow.GetProperty("workOrderNumber").GetString();
        Assert.False(string.IsNullOrEmpty(number));

        await Order(c, fai, casePart, "Test case");
        Assert.Equal(FaiPartStatus.Received, Find(await List(c), "SYN-Case").GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, Find(await List(c), "SYN-Case").GetProperty("workOrderId").ValueKind);

        await Order(c, standard, stdPart, "Test standard");
        Assert.Equal(FaiPartStatus.Received, Find(await List(c), "SYN-STD").GetProperty("status").GetString());

        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/wo/{linked}/close", new { faiResult = "Pass", reason = "Test pass" })).StatusCode);
        Assert.DoesNotContain(await List(c), r => r.GetProperty("partNumber").GetString() == "SYN-LINK");
        var stored = await Stored("SYN-LINK");
        Assert.Equal(FaiPartStatus.Completed, stored.Status);
        Assert.Equal(linked, stored.WorkOrderId);

        var review = await Order(c, fai, revPart, "Test review");
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/wo/{review}/close", new { faiResult = "Fail", reason = "Test out of tolerance" })).StatusCode);
        Assert.Equal(FaiPartStatus.InWork, Find(await List(c), "SYN-REV").GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/wo/{review}/fai-decision", new { decision = "not-accepted", note = "Test rejected" })).StatusCode);
        Assert.Equal(FaiPartStatus.InWork, Find(await List(c), "SYN-REV").GetProperty("status").GetString());

        var conceded = await Order(c, fai, noPart, "Test concession");
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/wo/{conceded}/close", new { faiResult = "Fail", reason = "Test other fail" })).StatusCode);
        Assert.Equal(FaiPartStatus.InWork, Find(await List(c), "SYN-NO").GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/wo/{conceded}/fai-decision", new { decision = "concession", note = "Test accepted by engineering" })).StatusCode);
        Assert.DoesNotContain(await List(c), r => r.GetProperty("partNumber").GetString() == "SYN-NO");
        Assert.Equal(FaiPartStatus.Completed, (await Stored("SYN-NO")).Status);

        var kept = await Order(c, fai, keepPart, "Test keep");
        Assert.Equal(kept, Find(await List(c), "SYN-KEEP").GetProperty("workOrderId").GetGuid());
        var copy = await Json(await c.PostAsync($"/api/wo/{kept}/duplicate", null));
        Assert.NotEqual(kept, copy.GetProperty("id").GetGuid());
        Assert.Equal(kept, Find(await List(c), "SYN-KEEP").GetProperty("workOrderId").GetGuid());

        var early = await Order(c, fai, latePart, "Test before the row");
        await Add("SYN-LATE");
        Assert.Equal(JsonValueKind.Null, Find(await List(c), "SYN-LATE").GetProperty("workOrderId").ValueKind);
        var dup = await Json(await c.PostAsync($"/api/wo/{early}/duplicate", null));
        Assert.Equal(dup.GetProperty("id").GetGuid(), Find(await List(c), "SYN-LATE").GetProperty("workOrderId").GetGuid());
        Assert.Equal(FaiPartStatus.InWork, Find(await List(c), "SYN-LATE").GetProperty("status").GetString());

        var ir = await Json(await c.PostAsJsonAsync("/api/inspections", new { partId = irPart, quantity = 1, reason = "Test incoming", priority = "Normal", include8D = false }));
        var fromIr = await Json(await c.PostAsJsonAsync($"/api/inspections/{ir.GetProperty("id").GetGuid()}/convert", new { typeId = fai }));
        var irRow = Find(await List(c), "SYN-IR");
        Assert.Equal(FaiPartStatus.InWork, irRow.GetProperty("status").GetString());
        Assert.Equal(fromIr.GetProperty("id").GetGuid(), irRow.GetProperty("workOrderId").GetGuid());
    }
}
