using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Torqd.Api.Quality;

namespace Torqd.Tests;

/// <summary>CAPA / 8D, complaints, suppliers, scorecards, SCARs and MRB dispositions.</summary>
[Collection("db")]
public class QmsCoreTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();
    static async Task<string> Error(HttpResponseMessage r) => (await Json(r)).GetProperty("error").GetString()!;

    async Task<HttpClient> UserWith(HttpClient admin, string email, params string[] perms)
    {
        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test " + email, permissions = perms }));
        await admin.PostAsJsonAsync("/api/users", new { displayName = "Test " + email, email, isActive = true, roleIds = new[] { Id(role) }, mustChangePassword = false, password = "test-password-2" });
        var c = app.Client();
        await c.PostAsJsonAsync("/api/auth/login", new { email, password = "test-password-2" });
        return c;
    }

    async Task<Guid> PartAsync(HttpClient admin, string pn = "TEST-QMS-1")
    {
        var line = Id(await Json(await admin.PostAsJsonAsync("/api/eng/lines", new { name = "Test QMS Line " + pn, isHidden = false })));
        return Id(await Json(await admin.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = pn, description = "Test rotor", drawingNumber = (string?)null, customer = (string?)null, notes = (string?)null })));
    }

    // ---- rules (no database) ----------------------------------------------

    [Fact]
    public void Rules_score_numbers_and_complaint_normalizing()
    {
        Assert.Equal((100.0m, "A"), QmsRules.Score(0, 100, 10, 0));
        Assert.Equal("D", QmsRules.Score(5000, 60, 2, 0).Rating);
        Assert.Equal("CAPA-2026-0003", QmsRules.NextNumber("CAPA", 2026, ["CAPA-2026-0002", "CAPA-2025-0009", "OTHER"]));
        var c = new ComplaintRecord { Category = "Safety", Severity = "Minor", ReceivedOn = new DateOnly(2026, 1, 10) };
        QmsRules.NormalizeComplaint(c);
        Assert.True(c.SafetyRelated);
        Assert.Equal("Critical", c.Severity);
        Assert.Equal(new DateOnly(2026, 1, 11), c.ResponseDue);
        Assert.True(QmsRules.NeedsCustomerApproval("Use as is"));
        Assert.False(QmsRules.NeedsCustomerApproval("Scrap"));
    }

    // ---- CAPA --------------------------------------------------------------

    [Fact]
    public async Task Capa_8d_gates_actions_and_closing()
    {
        var admin = await app.SetupAdminAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Client().GetAsync("/api/capa")).StatusCode);
        var part = await PartAsync(admin);
        var made = await admin.PostAsJsonAsync("/api/capa", new { title = "Test rotor DTV", partId = part, problem = "Test pulsation", dueDate = "2099-01-31" });
        Assert.Equal(HttpStatusCode.Created, made.StatusCode);
        var capa = await Json(made);
        var id = Id(capa);
        Assert.StartsWith("CAPA-", capa.GetProperty("number").GetString());
        Assert.Equal("TEST-QMS-1", (await Json(await admin.GetAsync($"/api/capa/{id}"))).GetProperty("capa").GetProperty("partNumber").GetString());

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/capa/{id}/status", new { status = "In progress" })).StatusCode);
        var noRoot = await admin.PostAsJsonAsync($"/api/capa/{id}/status", new { status = "Verifying" });
        Assert.Equal(HttpStatusCode.Conflict, noRoot.StatusCode);
        Assert.Contains("root cause", await Error(noRoot));

        await admin.PutAsJsonAsync($"/api/capa/{id}", new { title = "Test rotor DTV", rootCause = "Test chuck runout", rootCauseMethod = "5 Why" });
        Assert.Contains("action", await Error(await admin.PostAsJsonAsync($"/api/capa/{id}/status", new { status = "Verifying" })));
        var action = Id(await Json(await admin.PostAsJsonAsync($"/api/capa/{id}/actions", new { kind = "Corrective", description = "Test runout check at changeover", ownerName = "Test ME" })));
        Assert.Contains("Finish", await Error(await admin.PostAsJsonAsync($"/api/capa/{id}/status", new { status = "Verifying" })));
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/capa/{id}/actions/{action}/status", new { status = "Done" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/capa/{id}/status", new { status = "Verifying" })).StatusCode);

        Assert.Contains("effective", await Error(await admin.PostAsJsonAsync($"/api/capa/{id}/status", new { status = "Closed" })));
        await admin.PutAsJsonAsync($"/api/capa/{id}", new { title = "Test rotor DTV", rootCause = "Test chuck runout", verification = "Test no recurrence in 3 months" });
        Assert.Contains("Verify every action", await Error(await admin.PostAsJsonAsync($"/api/capa/{id}/status", new { status = "Closed" })));

        // Someone who can edit but not close can't verify or close.
        var editor = await UserWith(admin, "capa.editor@example.test", "capa.view", "capa.edit");
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.PostAsJsonAsync($"/api/capa/{id}/actions/{action}/status", new { status = "Verified" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/capa/{id}/actions/{action}/status", new { status = "Verified" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.PostAsJsonAsync($"/api/capa/{id}/status", new { status = "Closed" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/capa/{id}/status", new { status = "Closed" })).StatusCode);

        var closed = (await Json(await admin.GetAsync($"/api/capa/{id}"))).GetProperty("capa");
        Assert.Equal("Closed", closed.GetProperty("status").GetString());
        Assert.Equal("Test Admin", closed.GetProperty("closedByName").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/capa/{id}", new { title = "Test changed" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.DeleteAsync($"/api/capa/{id}")).StatusCode);
    }

    [Fact]
    public async Task Capa_numbers_are_unique_and_validated()
    {
        var admin = await app.SetupAdminAsync();
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/capa", new { title = "Test A", number = "CAPA-TEST-1" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/capa", new { title = "Test B", number = "capa-test-1" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/capa", new { title = "Test C", kind = "Sideways" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/capa", new { title = " " })).StatusCode);
        var viewer = await UserWith(admin, "capa.viewer@example.test", "capa.view");
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/capa")).StatusCode);
        var extra = await viewer.PostAsJsonAsync("/api/capa", new { title = "Test D" });
        Assert.Equal(HttpStatusCode.Created, extra.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.DeleteAsync($"/api/capa/{Id(await Json(extra))}")).StatusCode);
    }

    // ---- Complaints ------------------------------------------------------

    [Fact]
    public async Task Complaint_safety_escalates_and_needs_capa_to_close()
    {
        var admin = await app.SetupAdminAsync();
        var part = await PartAsync(admin);
        var made = await Json(await admin.PostAsJsonAsync("/api/complaints", new
        {
            title = "Test pedal pulsation", customerName = "Test Distributor", category = "Safety", severity = "Minor", partId = part,
            quantityAffected = 3, claimAmount = 125.50, receivedOn = "2026-03-02", description = "Test returns",
        }));
        var id = Id(made);
        Assert.StartsWith("CC-", made.GetProperty("number").GetString());
        var c = (await Json(await admin.GetAsync($"/api/complaints/{id}"))).GetProperty("complaint");
        Assert.Equal("Critical", c.GetProperty("severity").GetString());
        Assert.True(c.GetProperty("safetyRelated").GetBoolean());
        Assert.Equal("2026-03-03", c.GetProperty("responseDue").GetString());

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/complaints/{id}/status", new { status = "Investigating" })).StatusCode);
        Assert.Contains("response", await Error(await admin.PostAsJsonAsync($"/api/complaints/{id}/status", new { status = "Responded" })));
        await admin.PutAsJsonAsync($"/api/complaints/{id}", new { title = "Test pedal pulsation", customerName = "Test Distributor", response = "Test replaced", rootCause = "Test runout" });
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/complaints/{id}/status", new { status = "Responded" })).StatusCode);
        Assert.Contains("CAPA", await Error(await admin.PostAsJsonAsync($"/api/complaints/{id}/status", new { status = "Closed" })));

        var capa = await Json(await admin.PostAsync($"/api/complaints/{id}/capa", null));
        Assert.StartsWith("CAPA-", capa.GetProperty("number").GetString());
        var capaRec = (await Json(await admin.GetAsync($"/api/capa/{Id(capa)}"))).GetProperty("capa");
        Assert.Equal("Complaint", capaRec.GetProperty("source").GetString());
        Assert.Equal("Critical", capaRec.GetProperty("severity").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/complaints/{id}/capa", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/complaints/{id}/status", new { status = "Closed" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/complaints/{id}", new { title = "Test changed", customerName = "Test" })).StatusCode);

        var open = await Json(await admin.GetAsync("/api/complaints?status=open"));
        Assert.Equal(0, open.GetArrayLength());
    }

    [Fact]
    public async Task Complaint_reject_needs_close_permission_and_reason()
    {
        var admin = await app.SetupAdminAsync();
        var id = Id(await Json(await admin.PostAsJsonAsync("/api/complaints", new { title = "Test noise", customerName = "Test Fleet", category = "Noise / vibration", severity = "Minor" })));
        var worker = await UserWith(admin, "cc.worker@example.test", "complaints.view", "complaints.edit");
        Assert.Equal(HttpStatusCode.Forbidden, (await worker.PostAsJsonAsync($"/api/complaints/{id}/status", new { status = "Rejected", reason = "Test" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/complaints/{id}/status", new { status = "Rejected" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/complaints/{id}/status", new { status = "Rejected", reason = "Test installation error" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/complaints", new { title = "Test no customer" })).StatusCode);
    }

    // ---- Suppliers, scorecards, SCARs -----------------------------------

    [Fact]
    public async Task Supplier_approval_rules_scorecard_downgrade_and_scar_stages()
    {
        var admin = await app.SetupAdminAsync();
        var lab = Id(await Json(await admin.PostAsJsonAsync("/api/suppliers", new { name = "Test Cal Lab", supplierType = "Calibration lab", certification = "ISO 9001" })));
        Assert.Contains("17025", await Error(await admin.PostAsJsonAsync($"/api/suppliers/{lab}/status", new { status = "Approved" })));
        var risky = Id(await Json(await admin.PostAsJsonAsync("/api/suppliers", new { name = "Test Risky", risk = "High", certification = "None" })));
        Assert.Contains("conditionally", await Error(await admin.PostAsJsonAsync($"/api/suppliers/{risky}/status", new { status = "Approved" })));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/suppliers", new { name = "Test Bad Email", contactEmail = "nope" })).StatusCode);

        var made = await Json(await admin.PostAsJsonAsync("/api/suppliers", new { name = "Test Foundry", commodity = "Test castings", supplierType = "Material", certification = "IATF 16949" }));
        var sup = Id(made);
        Assert.Equal("SUP-0003", made.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/suppliers/{sup}/status", new { status = "Approved" })).StatusCode);

        var buyer = await UserWith(admin, "sq.buyer@example.test", "suppliers.view", "suppliers.edit");
        Assert.Equal(HttpStatusCode.Forbidden, (await buyer.PostAsJsonAsync($"/api/suppliers/{sup}/status", new { status = "Disqualified", reason = "Test" })).StatusCode);

        var card = await Json(await admin.PostAsJsonAsync($"/api/suppliers/{sup}/scorecards", new { period = "2026-Q3", qualityPpm = 5000, onTimePercent = 60, responsiveness = 2 }));
        Assert.Equal("D", card.GetProperty("rating").GetString());
        Assert.Equal("Conditional", card.GetProperty("supplierStatus").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/suppliers/{sup}/scorecards", new { period = "2026-Q3", qualityPpm = 1, onTimePercent = 99, responsiveness = 9 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/suppliers/{sup}/scorecards", new { period = "2026-Q4", qualityPpm = 1, onTimePercent = 120, responsiveness = 9 })).StatusCode);

        var scar = await Json(await admin.PostAsJsonAsync("/api/scars", new { supplierId = sup, title = "Test porosity", problem = "Test porosity on braking face", issuedOn = "2026-04-01" }));
        var sid = Id(scar);
        var rec = (await Json(await admin.GetAsync($"/api/scars/{sid}"))).GetProperty("scar");
        Assert.Equal("2026-05-01", rec.GetProperty("responseDue").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/scars/{sid}/status", new { status = "Root cause" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/scars/{sid}/status", new { status = "Containment" })).StatusCode);
        Assert.Contains("containment", await Error(await admin.PostAsJsonAsync($"/api/scars/{sid}/status", new { status = "Root cause" })));
        await admin.PutAsJsonAsync($"/api/scars/{sid}", new { title = "Test porosity", problem = "Test porosity", containment = "Test sorted stock" });
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/scars/{sid}/status", new { status = "Root cause" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/scars/{sid}/status", new { status = "Escalated" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/scars/{sid}/status", new { status = "Escalated", reason = "Test late" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/scars/{sid}/status", new { status = "Containment" })).StatusCode);

        // A supplier with SCARs can't be deleted.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/suppliers/{sup}")).StatusCode);
        var list = await Json(await admin.GetAsync("/api/suppliers?q=foundry"));
        Assert.Equal(1, list.GetArrayLength());
        Assert.Equal("D", list[0].GetProperty("rating").GetString());
        Assert.Equal(1, list[0].GetProperty("openScars").GetInt32());
    }

    // ---- MRB -------------------------------------------------------------

    [Fact]
    public async Task Mrb_dispositions_gate_ncr_closing()
    {
        var admin = await app.SetupAdminAsync();
        var part = await PartAsync(admin);
        var ncr = Id(await Json(await admin.PostAsJsonAsync("/api/ncr", new { partId = part, quantityAffected = 10, found = "Test burrs" })));

        Assert.Contains("repair decision", await Error(await admin.PostAsJsonAsync($"/api/ncr/{ncr}/close", new { })));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/ncr/{ncr}/mrb", new { disposition = "Burn", quantity = 1, justification = "Test" })).StatusCode);
        Assert.Contains("only 10", await Error(await admin.PostAsJsonAsync($"/api/ncr/{ncr}/mrb", new { disposition = "Scrap", quantity = 11, justification = "Test" })));

        var useAsIs = await Json(await admin.PostAsJsonAsync($"/api/ncr/{ncr}/mrb", new { disposition = "Use as is", quantity = 4, justification = "Test cosmetic only" }));
        Assert.True(useAsIs.GetProperty("customerApprovalRequired").GetBoolean());
        await admin.PostAsJsonAsync($"/api/ncr/{ncr}/mrb", new { disposition = "Scrap", quantity = 4, justification = "Test unusable" });
        Assert.Contains("customer's approval", await Error(await admin.PostAsJsonAsync($"/api/ncr/{ncr}/close", new { })));
        await admin.PostAsJsonAsync($"/api/ncr/{ncr}/mrb/{Id(useAsIs)}/approval", new { reference = "TEST-DEV-1" });
        Assert.Contains("8 of 10", await Error(await admin.PostAsJsonAsync($"/api/ncr/{ncr}/close", new { })));
        await admin.PostAsJsonAsync($"/api/ncr/{ncr}/mrb", new { disposition = "Rework", quantity = 2, justification = "Test deburr" });
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/ncr/{ncr}/close", new { })).StatusCode);
        Assert.Equal("Closed", (await Json(await admin.GetAsync($"/api/ncr/{ncr}"))).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/ncr/{ncr}/mrb", new { disposition = "Scrap", quantity = 1, justification = "Test" })).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/ncr/{ncr}/reopen", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/ncr/{ncr}/reopen", new { note = "Test more found" })).StatusCode);

        var capa = await Json(await admin.PostAsync($"/api/ncr/{ncr}/capa", null));
        var mrb = await Json(await admin.GetAsync($"/api/ncr/{ncr}/mrb"));
        Assert.Equal(3, mrb.GetProperty("dispositions").GetArrayLength());
        Assert.Equal(capa.GetProperty("number").GetString(), mrb.GetProperty("capas")[0].GetProperty("number").GetString());

        var noMrb = await UserWith(admin, "ncr.only@example.test", "ncr.view", "ncr.edit");
        Assert.Equal(HttpStatusCode.Forbidden, (await noMrb.PostAsJsonAsync($"/api/ncr/{ncr}/mrb", new { disposition = "Scrap", quantity = 1, justification = "Test" })).StatusCode);
    }

    [Fact]
    public async Task New_permissions_are_in_the_catalog()
    {
        var admin = await app.SetupAdminAsync();
        var perms = await Json(await admin.GetAsync("/api/permissions"));
        var keys = perms.EnumerateArray().Select(p => p.GetProperty("key").GetString()).ToHashSet();
        foreach (var k in new[] { "capa.close", "complaints.close", "suppliers.approve", "scar.close", "ncr.mrb", "inspections.delete" })
            Assert.Contains(k, keys);
        foreach (var k in new[] { "capa.view", "capa.edit", "planning.edit", "erp.view", "erp.manage" })
            Assert.DoesNotContain(k, keys);
    }
}
