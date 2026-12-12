using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Torqd.Api.Data;
using Torqd.Api.Endpoints;

namespace Torqd.Tests;

/// <summary>Raising an NCR from each source, an 8D with no NCR, and the Audits list.</summary>
[Collection("db")]
public class RaiseNcrAndAuditsTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    static bool Blank(JsonElement e, string name) => e.GetProperty(name).ValueKind == JsonValueKind.Null;
    static string Today()
    {
        TimeZoneInfo zone;
        try { zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York"); } catch { zone = TimeZoneInfo.Utc; }
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone)).ToString("yyyy-MM-dd");
    }

    async Task SeedLists()
    {
        using var scope = app.Services.CreateScope();
        await DropdownListEndpoints.SeedAsync(scope.ServiceProvider.GetRequiredService<TorqdDb>());
    }

    static async Task<Guid> LineAndPart(HttpClient c, string pn, string description)
    {
        var line = (await Json(await c.PostAsJsonAsync("/api/eng/lines", new { name = "Test Line " + pn, isHidden = false }))).GetProperty("id").GetGuid();
        return (await Json(await c.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = pn, description, drawingNumber = (string?)null, customer = (string?)null, notes = (string?)null }))).GetProperty("id").GetGuid();
    }

    static async Task<Guid> Drawing(HttpClient c, string number)
    {
        var form = new MultipartFormDataContent { { new StringContent("Released"), "status" }, { new ByteArrayContent(Encoding.UTF8.GetBytes("%PDF")), "files", number + ".pdf" }, { new StringContent(number), "numbers" }, { new StringContent("A"), "revisions" } };
        var res = await c.PostAsync("/api/eng/drawings/import", form);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await Json(res)).GetProperty("results")[0].GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Inspection_copies_what_it_has_and_a_pass_can_still_raise_an_ncr()
    {
        var c = await app.SetupAdminAsync();
        await SeedLists();
        var part = await LineAndPart(c, "TEST-INSP", "Test housing");
        var drawing = await Drawing(c, "TEST-DWG-INSP");
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/eng/parts/{part}/link", new { drawingId = drawing })).StatusCode);
        var type = (await Json(await c.PostAsJsonAsync("/api/wo-types", new { name = "Test Inspection", prefix = "TI", kind = "standard", color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();

        var made = await Json(await c.PostAsJsonAsync("/api/inspections", new { partId = part, quantity = 12, reason = "Test scratch", priority = "Normal", include8D = false, inspectionType = "AQL sampling", requestedDate = "2026-04-02" }));
        var id = made.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/inspections/{id}/report", new
        {
            sampleSize = 5, defectsFound = 2, criticalDefects = 1, minorDefects = 0, result = "Accepted",
            lines = new[]
            {
                new { parameter = "Length", specification = "10 mm", actual = "11 mm", result = "Fail" },
                new { parameter = "ShouldNotCopy", specification = "ok", actual = "ok", result = "Pass" },
            },
        })).StatusCode);
        var wo = (await Json(await c.PostAsJsonAsync($"/api/inspections/{id}/convert", new { typeId = type }))).GetProperty("id").GetGuid();

        var denied = app.Client();
        var role = (await Json(await c.PostAsJsonAsync("/api/roles", new { name = "Test No NCR", permissions = new[] { "inspections.view", "ncr.view" } }))).GetProperty("id").GetGuid();
        await c.PostAsJsonAsync("/api/users", new { displayName = "Test Viewer", email = "ncr.none@example.test", isActive = true, roleIds = new[] { role }, mustChangePassword = false, password = "test-password-2" });
        Assert.Equal(HttpStatusCode.OK, (await denied.PostAsJsonAsync("/api/auth/login", new { email = "ncr.none@example.test", password = "test-password-2" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsync($"/api/inspections/{id}/ncr", null)).StatusCode);

        var ncr = await Json(await c.PostAsync($"/api/inspections/{id}/ncr", null));
        Assert.Matches(@"^NCR-\d{4}-\d{4}$", ncr.GetProperty("number").GetString());
        var record = await Json(await c.GetAsync($"/api/ncr/{ncr.GetProperty("id").GetGuid()}"));
        Assert.Equal("TEST-INSP", record.GetProperty("partNumber").GetString());
        Assert.Equal("Test housing", record.GetProperty("partDescription").GetString());
        Assert.Equal(drawing, record.GetProperty("drawingId").GetGuid());
        Assert.Equal(12, record.GetProperty("quantityAffected").GetInt32());
        var found = record.GetProperty("found").GetString()!;
        Assert.Contains("Test scratch", found);
        Assert.Contains("Length, spec 10 mm, actual 11 mm, Fail", found);
        Assert.Contains("AQL defects: found 2, critical 1, minor 0", found);
        Assert.DoesNotContain("ShouldNotCopy", found);
        Assert.Equal("Test Admin", record.GetProperty("foundByName").GetString());
        Assert.Equal("2026-04-02", record.GetProperty("foundOn").GetString());
        Assert.Equal(wo, record.GetProperty("sourceWorkOrderId").GetGuid());
        Assert.Equal("inspection", record.GetProperty("sourceType").GetString());
        Assert.Equal(id, record.GetProperty("sourceId").GetGuid());
        Assert.Equal($"/inspections/{id}", record.GetProperty("source").GetProperty("href").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsync($"/api/inspections/{id}/ncr", null)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/ncr/{ncr.GetProperty("id").GetGuid()}", new { partId = part, drawingId = drawing, quantityAffected = 12, found = "Test edited", foundByName = "Test Someone", foundOn = "2026-04-03", number = record.GetProperty("number").GetString() })).StatusCode);
        var edited = await Json(await c.GetAsync($"/api/ncr/{ncr.GetProperty("id").GetGuid()}"));
        Assert.Equal("Test edited", edited.GetProperty("found").GetString());
        Assert.Equal("Test Someone", edited.GetProperty("foundByName").GetString());
        Assert.Equal("2026-04-03", edited.GetProperty("foundOn").GetString());
        Assert.Equal(drawing, edited.GetProperty("drawingId").GetGuid());
    }

    [Fact]
    public async Task Inspection_with_nothing_extra_leaves_the_blanks_blank()
    {
        var c = await app.SetupAdminAsync();
        var part = await LineAndPart(c, "TEST-INSP-BARE", "Test bare");
        var id = (await Json(await c.PostAsJsonAsync("/api/inspections", new { partId = part, priority = "Normal", include8D = false }))).GetProperty("id").GetGuid();
        var ncr = await Json(await c.PostAsync($"/api/inspections/{id}/ncr", null));
        var record = await Json(await c.GetAsync($"/api/ncr/{ncr.GetProperty("id").GetGuid()}"));
        Assert.Equal("TEST-INSP-BARE", record.GetProperty("partNumber").GetString());
        Assert.Equal("Test bare", record.GetProperty("partDescription").GetString());
        Assert.True(Blank(record, "quantityAffected"));
        Assert.True(Blank(record, "found"));
        Assert.True(Blank(record, "drawingId"));
        Assert.True(Blank(record, "sourceWorkOrder"));
        Assert.Equal("Test Admin", record.GetProperty("foundByName").GetString());
        Assert.False(Blank(record, "foundOn"));
    }

    [Fact]
    public async Task Fai_copies_the_result_note_and_a_blank_fai_stays_blank()
    {
        var c = await app.SetupAdminAsync();
        var part = await LineAndPart(c, "TEST-FAI", "Test caliper");
        var orderDrawing = await Drawing(c, "TEST-DWG-FAI");
        var partDrawing = await Drawing(c, "TEST-DWG-PART");
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/eng/parts/{part}/link", new { drawingId = partDrawing })).StatusCode);
        var type = (await Json(await c.PostAsJsonAsync("/api/wo-types", new { name = "Test FAI", prefix = "TF", kind = "fai", color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();

        var bare = (await Json(await c.PostAsJsonAsync("/api/wo", new { typeId = type, title = "Test bare FAI", signOffRequired = false }))).GetProperty("id").GetGuid();
        var bareNcr = await Json(await c.PostAsync($"/api/wo/{bare}/fai-ncr", null));
        var bareRec = await Json(await c.GetAsync($"/api/ncr/{bareNcr.GetProperty("id").GetGuid()}"));
        Assert.True(Blank(bareRec, "partNumber"));
        Assert.True(Blank(bareRec, "partDescription"));
        Assert.True(Blank(bareRec, "drawingId"));
        Assert.True(Blank(bareRec, "quantityAffected"));
        Assert.True(Blank(bareRec, "found"));
        Assert.Equal("Test Admin", bareRec.GetProperty("foundByName").GetString());
        Assert.Equal(Today(), bareRec.GetProperty("foundOn").GetString());
        Assert.Equal(bare, bareRec.GetProperty("sourceWorkOrderId").GetGuid());
        Assert.Equal("fai", bareRec.GetProperty("sourceType").GetString());
        Assert.Equal($"/work-orders/{bare}", bareRec.GetProperty("source").GetProperty("href").GetString());

        var id = (await Json(await c.PostAsJsonAsync("/api/wo", new
        {
            typeId = type, title = "Test FAI pass", partId = part, signOffRequired = false, findings = "Test should not be the finding",
            drawingIds = new[] { orderDrawing },
            found = new { dateDiscovered = "2026-05-01", discoveredBy = "Test Inspector", qtyAffected = 4 },
        }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/wo/{id}/close", new { reason = "Test out of round", faiResult = "Pass" })).StatusCode);
        var ncr = await Json(await c.PostAsync($"/api/wo/{id}/fai-ncr", null));
        var record = await Json(await c.GetAsync($"/api/ncr/{ncr.GetProperty("id").GetGuid()}"));
        Assert.Equal("TEST-FAI", record.GetProperty("partNumber").GetString());
        Assert.Equal("Test caliper", record.GetProperty("partDescription").GetString());
        Assert.Equal(orderDrawing, record.GetProperty("drawingId").GetGuid());
        Assert.Equal(4, record.GetProperty("quantityAffected").GetInt32());
        Assert.Equal("Test out of round", record.GetProperty("found").GetString());
        Assert.DoesNotContain("should not", record.GetProperty("found").GetString());
        Assert.Equal("Test Inspector", record.GetProperty("foundByName").GetString());
        Assert.Equal("2026-05-01", record.GetProperty("foundOn").GetString());
        Assert.Equal(id, record.GetProperty("sourceWorkOrderId").GetGuid());
        Assert.Equal("fai", record.GetProperty("sourceType").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsync($"/api/wo/{id}/fai-ncr", null)).StatusCode);
    }

    [Fact]
    public async Task Work_order_including_a_repair_copies_findings_and_leaves_the_rest_blank()
    {
        var c = await app.SetupAdminAsync();
        var part = await LineAndPart(c, "TEST-REP", "Test bracket");
        var type = (await Json(await c.PostAsJsonAsync("/api/wo-types", new { name = "Test Repair", prefix = "TR", kind = "repair", color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();
        var bareType = (await Json(await c.PostAsJsonAsync("/api/wo-types", new { name = "Test Standard", prefix = "TS", kind = "standard", color = "orange", isActive = true, nextNumber = 1 }))).GetProperty("id").GetGuid();

        var bare = (await Json(await c.PostAsJsonAsync("/api/wo", new { typeId = bareType, title = "Test bare order", signOffRequired = false }))).GetProperty("id").GetGuid();
        var bareNcr = await Json(await c.PostAsync($"/api/wo/{bare}/ncr", null));
        var bareRec = await Json(await c.GetAsync($"/api/ncr/{bareNcr.GetProperty("id").GetGuid()}"));
        Assert.True(Blank(bareRec, "partNumber"));
        Assert.True(Blank(bareRec, "found"));
        Assert.True(Blank(bareRec, "quantityAffected"));
        Assert.True(Blank(bareRec, "drawingId"));
        Assert.Equal("Test Admin", bareRec.GetProperty("foundByName").GetString());
        Assert.Equal(Today(), bareRec.GetProperty("foundOn").GetString());
        Assert.Equal("work-order", bareRec.GetProperty("sourceType").GetString());
        Assert.Equal(bare, bareRec.GetProperty("sourceWorkOrderId").GetGuid());

        var id = (await Json(await c.PostAsJsonAsync("/api/wo", new
        {
            typeId = type, title = "Test repair", partId = part, signOffRequired = false, findings = "Test cracked ear",
            found = new { dateDiscovered = "2026-05-11", discoveredBy = "Test Tech", qtyAffected = 2 },
        }))).GetProperty("id").GetGuid();
        var ncr = await Json(await c.PostAsync($"/api/wo/{id}/ncr", null));
        var record = await Json(await c.GetAsync($"/api/ncr/{ncr.GetProperty("id").GetGuid()}"));
        Assert.Equal("TEST-REP", record.GetProperty("partNumber").GetString());
        Assert.Equal("Test bracket", record.GetProperty("partDescription").GetString());
        Assert.True(Blank(record, "drawingId"));
        Assert.Equal("Test cracked ear", record.GetProperty("found").GetString());
        Assert.Equal(2, record.GetProperty("quantityAffected").GetInt32());
        Assert.Equal("Test Tech", record.GetProperty("foundByName").GetString());
        Assert.Equal("2026-05-11", record.GetProperty("foundOn").GetString());
        Assert.Equal(id, record.GetProperty("sourceWorkOrderId").GetGuid());
        Assert.Equal("work-order", record.GetProperty("sourceType").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsync($"/api/wo/{bare}/fai-ncr", null)).StatusCode);
    }

    [Fact]
    public async Task Complaint_scar_and_supplier_set_the_link_and_leave_missing_fields_blank()
    {
        var c = await app.SetupAdminAsync();
        var part = await LineAndPart(c, "TEST-CC", "Test pedal");
        var drawing = await Drawing(c, "TEST-DWG-CC");
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/eng/parts/{part}/link", new { drawingId = drawing })).StatusCode);

        var complaint = (await Json(await c.PostAsJsonAsync("/api/complaints", new { title = "Test noise", customerName = "Test Distributor", partId = part, quantityAffected = 6, receivedOn = "2026-06-15", description = "Test squeal on apply" }))).GetProperty("id").GetGuid();
        var ncr = await Json(await c.PostAsync($"/api/complaints/{complaint}/ncr", null));
        var record = await Json(await c.GetAsync($"/api/ncr/{ncr.GetProperty("id").GetGuid()}"));
        Assert.Equal("TEST-CC", record.GetProperty("partNumber").GetString());
        Assert.Equal("Test pedal", record.GetProperty("partDescription").GetString());
        Assert.Equal(drawing, record.GetProperty("drawingId").GetGuid());
        Assert.Equal(6, record.GetProperty("quantityAffected").GetInt32());
        Assert.Equal("Test squeal on apply", record.GetProperty("found").GetString());
        Assert.Equal("Test Admin", record.GetProperty("foundByName").GetString());
        Assert.Equal("2026-06-15", record.GetProperty("foundOn").GetString());
        Assert.True(Blank(record, "sourceWorkOrder"));
        Assert.Equal("complaint", record.GetProperty("sourceType").GetString());
        Assert.Equal(ncr.GetProperty("id").GetGuid(), (await Json(await c.GetAsync($"/api/complaints/{complaint}"))).GetProperty("ncr").GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsync($"/api/complaints/{complaint}/ncr", null)).StatusCode);

        var bareComplaint = (await Json(await c.PostAsJsonAsync("/api/complaints", new { title = "Test bare complaint", customerName = "Test Distributor", receivedOn = "2026-06-16" }))).GetProperty("id").GetGuid();
        var bareNcr = await Json(await c.PostAsync($"/api/complaints/{bareComplaint}/ncr", null));
        var bareRec = await Json(await c.GetAsync($"/api/ncr/{bareNcr.GetProperty("id").GetGuid()}"));
        Assert.True(Blank(bareRec, "partNumber"));
        Assert.True(Blank(bareRec, "partDescription"));
        Assert.True(Blank(bareRec, "drawingId"));
        Assert.True(Blank(bareRec, "quantityAffected"));
        Assert.True(Blank(bareRec, "found"));
        Assert.Equal("2026-06-16", bareRec.GetProperty("foundOn").GetString());

        var supplier = (await Json(await c.PostAsJsonAsync("/api/suppliers", new { name = "Test Foundry" }))).GetProperty("id").GetGuid();
        var scar = (await Json(await c.PostAsJsonAsync("/api/scars", new { supplierId = supplier, title = "Test porosity", problem = "Test holes in the casting", partId = part, quantityAffected = 9 }))).GetProperty("id").GetGuid();
        var scarNcr = await Json(await c.PostAsync($"/api/scars/{scar}/ncr", null));
        var scarRec = await Json(await c.GetAsync($"/api/ncr/{scarNcr.GetProperty("id").GetGuid()}"));
        Assert.Equal("TEST-CC", scarRec.GetProperty("partNumber").GetString());
        Assert.Equal("Test pedal", scarRec.GetProperty("partDescription").GetString());
        Assert.Equal(drawing, scarRec.GetProperty("drawingId").GetGuid());
        Assert.Equal(9, scarRec.GetProperty("quantityAffected").GetInt32());
        Assert.Equal("Test holes in the casting", scarRec.GetProperty("found").GetString());
        Assert.Equal(Today(), scarRec.GetProperty("foundOn").GetString());
        Assert.True(Blank(scarRec, "sourceWorkOrder"));
        Assert.Equal("scar", scarRec.GetProperty("sourceType").GetString());
        Assert.Equal(scarNcr.GetProperty("id").GetGuid(), (await Json(await c.GetAsync($"/api/scars/{scar}"))).GetProperty("ncr").GetProperty("id").GetGuid());

        var bareScar = (await Json(await c.PostAsJsonAsync("/api/scars", new { supplierId = supplier, title = "Test late", problem = "Test missed the date" }))).GetProperty("id").GetGuid();
        var bareScarNcr = await Json(await c.PostAsync($"/api/scars/{bareScar}/ncr", null));
        var bareScarRec = await Json(await c.GetAsync($"/api/ncr/{bareScarNcr.GetProperty("id").GetGuid()}"));
        Assert.Equal("Test missed the date", bareScarRec.GetProperty("found").GetString());
        Assert.True(Blank(bareScarRec, "partNumber"));
        Assert.True(Blank(bareScarRec, "quantityAffected"));
        Assert.True(Blank(bareScarRec, "drawingId"));

        var supNcr = await Json(await c.PostAsync($"/api/suppliers/{supplier}/ncr", null));
        var supRec = await Json(await c.GetAsync($"/api/ncr/{supNcr.GetProperty("id").GetGuid()}"));
        Assert.True(Blank(supRec, "partNumber"));
        Assert.True(Blank(supRec, "partDescription"));
        Assert.True(Blank(supRec, "drawingId"));
        Assert.True(Blank(supRec, "quantityAffected"));
        Assert.True(Blank(supRec, "found"));
        Assert.True(Blank(supRec, "sourceWorkOrder"));
        Assert.Equal("Test Admin", supRec.GetProperty("foundByName").GetString());
        Assert.Equal(Today(), supRec.GetProperty("foundOn").GetString());
        Assert.Equal("supplier", supRec.GetProperty("sourceType").GetString());
        Assert.Equal($"/m/suppliers/{supplier}", supRec.GetProperty("source").GetProperty("href").GetString());
        var listed = await Json(await c.GetAsync($"/api/suppliers/{supplier}"));
        Assert.Contains(listed.GetProperty("ncrs").EnumerateArray(), n => n.GetProperty("id").GetGuid() == supNcr.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Eight_d_can_be_created_with_no_ncr_and_a_customer_and_supplier()
    {
        var c = await app.SetupAdminAsync();
        var customer = (await Json(await c.PostAsJsonAsync("/api/eng/customers", new { name = "Test Retailer", isHidden = false }))).GetProperty("id").GetGuid();
        var supplier = (await Json(await c.PostAsJsonAsync("/api/suppliers", new { name = "Test Plater" }))).GetProperty("id").GetGuid();
        var made = await c.PostAsJsonAsync("/api/capa", new { title = "Test 8D", source = "Other", customerId = customer, supplierId = supplier });
        Assert.Equal(HttpStatusCode.Created, made.StatusCode);
        var id = (await Json(made)).GetProperty("id").GetGuid();
        var detail = await Json(await c.GetAsync($"/api/capa/{id}"));
        var capa = detail.GetProperty("capa");
        Assert.Equal("Other", capa.GetProperty("source").GetString());
        Assert.True(Blank(capa, "ncrId"));
        Assert.True(Blank(capa, "complaintId"));
        Assert.Equal(customer, capa.GetProperty("customerId").GetGuid());
        Assert.Equal(supplier, capa.GetProperty("supplierId").GetGuid());
        Assert.Equal("Test Retailer", detail.GetProperty("customer").GetProperty("name").GetString());
        Assert.Equal("Test Plater", detail.GetProperty("supplier").GetProperty("name").GetString());
        Assert.True(Blank(detail, "ncr"));
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/capa/{id}", new { title = "Test 8D", source = "Audit", customerId = customer, supplierId = supplier })).StatusCode);
        Assert.Equal("Audit", (await Json(await c.GetAsync($"/api/capa/{id}"))).GetProperty("capa").GetProperty("source").GetString());
    }

    [Fact]
    public async Task Audits_list_released_forms_and_leave_unreleased_numbers_blank()
    {
        var c = await app.SetupAdminAsync();
        var first = await Json(await c.GetAsync("/api/audits"));
        var forms = first.GetProperty("forms").EnumerateArray().ToList();
        Assert.Contains(forms, f => f.GetProperty("key").GetString() == "iso9001-2026-audit-checklist");
        Assert.Contains(forms, f => f.GetProperty("key").GetString() == "iso9001-2026-audit-schedule");
        Assert.Contains(forms, f => f.GetProperty("key").GetString() == "iso9001-2026-audit-report");
        Assert.True(forms.Count > 3);
        Assert.All(forms, f =>
        {
            Assert.True(Blank(f, "documentId"));
            Assert.True(Blank(f, "rev"));
            Assert.False(f.GetProperty("released").GetBoolean());
        });

        var viewer = app.Client();
        var role = (await Json(await c.PostAsJsonAsync("/api/roles", new { name = "Test Forms View", permissions = new[] { "forms.view" } }))).GetProperty("id").GetGuid();
        await c.PostAsJsonAsync("/api/users", new { displayName = "Test Forms", email = "forms.view@example.test", isActive = true, roleIds = new[] { role }, mustChangePassword = false, password = "test-password-2" });
        Assert.Equal(HttpStatusCode.OK, (await viewer.PostAsJsonAsync("/api/auth/login", new { email = "forms.view@example.test", password = "test-password-2" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/audits")).StatusCode);
        var none = app.Client();
        var noRole = (await Json(await c.PostAsJsonAsync("/api/roles", new { name = "Test No Forms", permissions = new[] { "wo.view" } }))).GetProperty("id").GetGuid();
        await c.PostAsJsonAsync("/api/users", new { displayName = "Test No Forms", email = "forms.none@example.test", isActive = true, roleIds = new[] { noRole }, mustChangePassword = false, password = "test-password-2" });
        Assert.Equal(HttpStatusCode.OK, (await none.PostAsJsonAsync("/api/auth/login", new { email = "forms.none@example.test", password = "test-password-2" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await none.GetAsync("/api/audits")).StatusCode);

        var started = await c.PostAsJsonAsync("/api/forms/built", new { title = "Test Internal Audit Checklist", libraryKey = "iso9001-2026-audit-checklist", category = "Audits" });
        Assert.Equal(HttpStatusCode.Created, started.StatusCode);
        var design = (await Json(started)).GetProperty("id").GetGuid();
        var draft = (await Json(await c.GetAsync("/api/audits"))).GetProperty("forms").EnumerateArray().Single(f => f.GetProperty("key").GetString() == "iso9001-2026-audit-checklist");
        Assert.Equal(design, draft.GetProperty("designId").GetGuid());
        Assert.True(Blank(draft, "documentId"));
        Assert.False(draft.GetProperty("released").GetBoolean());

        await c.PutAsJsonAsync($"/api/forms/built/{design}", new { title = "Test Internal Audit Checklist", documentId = "FRM-GEN-901", category = "Audits" });
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/forms/built/{design}/release", new { rev = "B", changeDescription = "Initial release", password = "test-password-1" })).StatusCode);
        var released = (await Json(await c.GetAsync("/api/audits"))).GetProperty("forms").EnumerateArray().Single(f => f.GetProperty("key").GetString() == "iso9001-2026-audit-checklist");
        Assert.Equal("FRM-GEN-901", released.GetProperty("documentId").GetString());
        Assert.Equal("B", released.GetProperty("rev").GetString());
        Assert.True(released.GetProperty("released").GetBoolean());
        var schedule = (await Json(await c.GetAsync("/api/audits"))).GetProperty("forms").EnumerateArray().Single(f => f.GetProperty("key").GetString() == "iso9001-2026-audit-schedule");
        Assert.True(Blank(schedule, "documentId"));

        var entry = (await Json(await c.PostAsJsonAsync($"/api/forms/built/{design}/entries", new { }))).GetProperty("id").GetGuid();
        var records = (await Json(await c.GetAsync("/api/audits"))).GetProperty("records");
        Assert.Contains(records.EnumerateArray(), r => r.GetProperty("id").GetGuid() == entry && r.GetProperty("documentId").GetString() == "FRM-GEN-901");
    }
}
