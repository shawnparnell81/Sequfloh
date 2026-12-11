using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Torqd.Api.Erp;

namespace Torqd.Tests;

/// <summary>
/// A stand-in for NetSuite that checks requests the way NetSuite does: the token request must be a client-credentials
/// grant with a JWT bearer assertion signed PS256 by the mapped certificate, with the right kid, iss, aud and scope, and exp
/// less than 60 minutes after iat. SuiteQL calls must carry Bearer and Prefer: transient, and page by limit/offset.
/// </summary>
public class FakeNetSuite : HttpMessageHandler
{
    public RSA Key { get; } = RSA.Create(3072);
    public const string Account = "1234567_SB1";
    public const string ClientId = "test-client-id";
    public const string CertId = "test-cert-id";
    public const string Base = "https://1234567-sb1.suitetalk.api.netsuite.com";
    public int TokenCalls, QueryCalls, Throttle;
    public List<string> Errors { get; } = [];
    public Dictionary<string, List<JsonObject>> Data { get; } = new();
    public List<(string Method, string Path, JsonObject? Body)> Writes { get; } = [];

    static byte[] B64(string s) { s = s.Replace('-', '+').Replace('_', '/'); return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=')); }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
    {
        var path = req.RequestUri!.AbsolutePath;
        if (!req.RequestUri.ToString().StartsWith(Base)) return Err(404, "wrong host " + req.RequestUri.Host);
        if (path == "/services/rest/auth/oauth2/v1/token")
        {
            TokenCalls++;
            var form = (await req.Content!.ReadAsStringAsync(ct)).Split('&').Select(p => p.Split('=')).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
            if (form.GetValueOrDefault("grant_type") != "client_credentials") return Oauth("unsupported_grant_type");
            if (form.GetValueOrDefault("client_assertion_type") != "urn:ietf:params:oauth:client-assertion-type:jwt-bearer") return Oauth("invalid_request");
            var parts = form["client_assertion"].Split('.');
            var head = JsonNode.Parse(B64(parts[0]))!; var body = JsonNode.Parse(B64(parts[1]))!;
            var ok = Key.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), B64(parts[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
            void Check(bool c, string why) { if (!c) Errors.Add(why); }
            Check(ok, "bad signature");
            Check(head["typ"]?.ToString() == "JWT", "typ"); Check(head["alg"]?.ToString() == "PS256", "alg"); Check(head["kid"]?.ToString() == CertId, "kid");
            Check(body["iss"]?.ToString() == ClientId, "iss"); Check(body["aud"]?.ToString() == Base + "/services/rest/auth/oauth2/v1/token", "aud");
            Check(body["scope"]?.ToString() == "rest_webservices", "scope");
            var iat = body["iat"]!.GetValue<long>(); var exp = body["exp"]!.GetValue<long>();
            Check(exp > iat && exp - iat < 3600, "exp must be within 60 minutes of iat");
            if (Errors.Count > 0) return Oauth("invalid_client");
            return Json(200, new JsonObject { ["access_token"] = "fake-access-token", ["expires_in"] = 3600, ["token_type"] = "Bearer" });
        }
        if (req.Headers.Authorization?.ToString() != "Bearer fake-access-token") return Err(401, "Invalid login attempt.", "INVALID_LOGIN");
        if (path == "/services/rest/query/v1/suiteql")
        {
            QueryCalls++;
            if (Throttle > 0) { Throttle--; return Err(429, "Concurrent request limit exceeded. Request blocked.", "CONCURRENCY_LIMIT_EXCEEDED"); }
            if (!req.Headers.TryGetValues("Prefer", out var prefer) || !prefer.Contains("transient")) return Err(400, "Prefer: transient is required", "INVALID_HEADER");
            var qs = System.Web.HttpUtility.ParseQueryString(req.RequestUri.Query);
            var limit = int.Parse(qs["limit"]!); var offset = int.Parse(qs["offset"]!);
            if (limit > 1000 || offset % limit != 0) return Err(400, "bad paging", "INVALID_PARAMETER");
            var q = JsonNode.Parse(await req.Content!.ReadAsStringAsync(ct))!["q"]!.ToString();
            var table = q.Contains("FROM item") ? "item" : q.Contains("FROM vendor") ? "vendor" : q.Contains("FROM customer") ? "customer" : q.Contains("RtnAuth") ? "rma" : "subsidiary";
            var all = Data.GetValueOrDefault(table) ?? [new JsonObject { ["id"] = "1", ["name"] = "Test Parent Company" }];
            var page = all.Skip(offset).Take(limit).Select(o => (JsonNode)o.DeepClone()).ToArray();
            return Json(200, new JsonObject { ["items"] = new JsonArray(page), ["hasMore"] = offset + limit < all.Count, ["count"] = page.Length, ["offset"] = offset, ["totalResults"] = all.Count });
        }
        if (path.StartsWith("/services/rest/record/v1/"))
        {
            var body = req.Content is null ? null : JsonNode.Parse(await req.Content.ReadAsStringAsync(ct))?.AsObject();
            Writes.Add((req.Method.Method, path, body));
            var res = new HttpResponseMessage(HttpStatusCode.NoContent);
            res.Headers.Location = new Uri($"{Base}/services/rest/record/v1/inventoryAdjustment/{900 + Writes.Count}");
            return res;
        }
        return Err(404, "Record does not exist.", "NONEXISTENT_ID");
    }

    static HttpResponseMessage Json(int status, JsonObject o) => new((HttpStatusCode)status) { Content = new StringContent(o.ToJsonString(), Encoding.UTF8, "application/json") };
    static HttpResponseMessage Oauth(string error) => Json(400, new JsonObject { ["error"] = error });
    static HttpResponseMessage Err(int status, string detail, string code = "INVALID_REQUEST") =>
        Json(status, new JsonObject { ["status"] = status, ["o:errorDetails"] = new JsonArray(new JsonObject { ["detail"] = detail, ["o:errorCode"] = code }) });

    public string PrivatePem() => Key.ExportPkcs8PrivateKeyPem();
}

/// <summary>The app wired to the fake NetSuite.</summary>
public class NetSuiteApp : TestApp
{
    public FakeNetSuite Fake { get; } = new();
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("NetSuite:AccountId", FakeNetSuite.Account);
        builder.UseSetting("NetSuite:ClientId", FakeNetSuite.ClientId);
        builder.UseSetting("NetSuite:CertificateId", FakeNetSuite.CertId);
        builder.UseSetting("NetSuite:PrivateKeyPem", Fake.PrivatePem().Replace("\n", "\\n")); // as pasted on one line in Render
        builder.UseSetting("NetSuite:WriteBackEnabled", "true");
        builder.UseSetting("NetSuite:ScrapAccountId", "123");
        builder.UseSetting("NetSuite:LocationId", "7");
        builder.ConfigureServices(s => s.AddHttpClient("netsuite").ConfigurePrimaryHttpMessageHandler(() => Fake));
    }
}

[Collection("db")]
public class NetSuiteTests(TestApp app) : IAsyncLifetime
{
    NetSuiteApp ns = null!;
    public async Task InitializeAsync()
    {
        await app.ResetAsync();
        NetSuiteAuth.Reset();
        NetSuiteClient.BaseDelay = TimeSpan.Zero;
        ns = new NetSuiteApp();
    }
    public async Task DisposeAsync() { NetSuiteAuth.Reset(); await ns.DisposeAsync(); }

    static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public void Assertion_has_the_claims_netsuite_requires()
    {
        using var rsa = RSA.Create(4096);
        var o = new NetSuiteOptions { AccountId = "7654321", ClientId = "cid", CertificateId = "kid-1", PrivateKeyPem = rsa.ExportPkcs8PrivateKeyPem(), Scope = "rest_webservices, restlets" };
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var jwt = NetSuiteAuth.CreateAssertion(o, now, "jti-1");
        var p = jwt.Split('.');
        static string Dec(string s) { s = s.Replace('-', '+').Replace('_', '/'); return Encoding.UTF8.GetString(Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='))); }
        var head = JsonNode.Parse(Dec(p[0]))!; var body = JsonNode.Parse(Dec(p[1]))!;
        Assert.Equal("PS256", head["alg"]!.ToString());
        Assert.Equal("kid-1", head["kid"]!.ToString());
        Assert.Equal("https://7654321.suitetalk.api.netsuite.com/services/rest/auth/oauth2/v1/token", body["aud"]!.ToString());
        Assert.Equal("rest_webservices,restlets", body["scope"]!.ToString());
        Assert.True(body["exp"]!.GetValue<long>() - body["iat"]!.GetValue<long>() < 3600);
        Assert.Equal("https://1234567-sb1.suitetalk.api.netsuite.com", new NetSuiteOptions { AccountId = "1234567_SB1" }.BaseUrl);

        using var small = RSA.Create(2048);
        var e = Assert.Throws<NetSuiteException>(() => NetSuiteAuth.CreateAssertion(with_key(small), now));
        Assert.Contains("3072 or 4096", e.Message);
        using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var ecJwt = NetSuiteAuth.CreateAssertion(new NetSuiteOptions { AccountId = "1", ClientId = "c", CertificateId = "k", PrivateKeyPem = ec.ExportPkcs8PrivateKeyPem() }, now);
        Assert.Equal("ES256", JsonNode.Parse(Dec(ecJwt.Split('.')[0]))!["alg"]!.ToString());
        Assert.Equal(("Record does not exist.", "NONEXISTENT_ID"), NetSuiteClient.ParseError("{\"status\":404,\"o:errorDetails\":[{\"detail\":\"Record does not exist.\",\"o:errorCode\":\"NONEXISTENT_ID\"}]}"));
    }

    static NetSuiteOptions with_key(RSA k) => new() { AccountId = "7654321", ClientId = "cid", CertificateId = "kid-1", PrivateKeyPem = k.ExportPkcs8PrivateKeyPem() };

    [Fact]
    public async Task Test_connection_pulls_link_and_rma_opens_a_complaint()
    {
        var admin = await ns.SetupAdminAsync();
        var status = await Json(await admin.GetAsync("/api/netsuite/status"));
        Assert.True(status.GetProperty("configured").GetBoolean());
        Assert.True(status.GetProperty("sandbox").GetBoolean());
        Assert.DoesNotContain("PRIVATE KEY", status.GetRawText());

        var test = await Json(await admin.PostAsJsonAsync("/api/netsuite/test", new { }));
        Assert.True(test.GetProperty("ok").GetBoolean(), test.GetRawText() + string.Join(",", ns.Fake.Errors));
        Assert.Equal("Test Parent Company", test.GetProperty("subsidiary").GetString());

        // A part and a supplier that NetSuite should match.
        var line = (await Json(await admin.PostAsJsonAsync("/api/eng/lines", new { name = "Test NS Line", isHidden = false }))).GetProperty("id").GetGuid();
        var part = (await Json(await admin.PostAsJsonAsync("/api/eng/parts", new { productLineId = line, partNumber = "TEST-NS-ITEM-5", description = "Test", drawingNumber = (string?)null, customer = (string?)null, notes = (string?)null }))).GetProperty("id").GetGuid();
        var sup = (await Json(await admin.PostAsJsonAsync("/api/suppliers", new { name = "Test Vendor Foundry" }))).GetProperty("id").GetGuid();

        // 2,500 items forces three pages of 1,000.
        ns.Fake.Data["item"] = Enumerable.Range(1, 2500).Select(i => new JsonObject { ["id"] = i.ToString(), ["itemid"] = $"TEST-NS-ITEM-{i}", ["displayname"] = $"Test item {i}", ["isinactive"] = "F" }).ToList();
        ns.Fake.Data["vendor"] = [new JsonObject { ["id"] = "55", ["entityid"] = "V-55", ["companyname"] = "Test Vendor Foundry" }];
        ns.Fake.Data["rma"] = [new JsonObject { ["id"] = "901", ["tranid"] = "RMA-TEST-1", ["customername"] = "Test Retail Chain", ["memo"] = "Test pulsation returns", ["trandate"] = "2026-11-30" }];
        ns.Fake.Throttle = 2; // NetSuite says 429 twice; the client backs off and retries.

        var runs = await Json(await admin.PostAsJsonAsync("/api/netsuite/sync", new { full = true }));
        Assert.All(runs.EnumerateArray(), r => Assert.Equal("ok", r.GetProperty("outcome").GetString()));
        var item = runs.EnumerateArray().First(r => r.GetProperty("kind").GetString() == "item");
        Assert.Equal(2500, item.GetProperty("read").GetInt32());
        Assert.Equal(1, item.GetProperty("linked").GetInt32());
        Assert.Empty(ns.Fake.Errors);
        Assert.Equal(1, ns.Fake.TokenCalls); // one token reused for every call

        Assert.Equal("55", (await Json(await admin.GetAsync($"/api/suppliers/{sup}"))).GetProperty("supplier").GetProperty("erpId").GetString());
        var complaints = await Json(await admin.GetAsync("/api/complaints?q=RMA-TEST-1"));
        Assert.Equal(1, complaints.GetArrayLength());
        Assert.Equal("Received", complaints[0].GetProperty("status").GetString());

        // Running again doesn't double anything.
        await admin.PostAsJsonAsync("/api/netsuite/sync", new { full = true });
        Assert.Equal(1, (await Json(await admin.GetAsync("/api/complaints?q=RMA-TEST-1"))).GetArrayLength());
        Assert.Equal(500, (await Json(await admin.GetAsync("/api/netsuite/records?kind=item"))).GetArrayLength()); // the list shows the first 500

        // MRB scrap goes back to NetSuite as an inventory adjustment, upserted by external id.
        var ncr = (await Json(await admin.PostAsJsonAsync("/api/ncr", new { partId = part, quantityAffected = 4, found = "Test crack" }))).GetProperty("id").GetGuid();
        var mrb = (await Json(await admin.PostAsJsonAsync($"/api/ncr/{ncr}/mrb", new { disposition = "Scrap", quantity = 4, justification = "Test unusable" }))).GetProperty("id").GetGuid();
        var queued = await Json(await admin.PostAsJsonAsync($"/api/ncr/{ncr}/mrb/{mrb}/netsuite", new { }));
        Assert.StartsWith("TORQD-MRB-", queued.GetProperty("externalId").GetString());
        var again = await Json(await admin.PostAsJsonAsync($"/api/ncr/{ncr}/mrb/{mrb}/netsuite", new { }));
        Assert.Equal(queued.GetProperty("id").GetGuid(), again.GetProperty("id").GetGuid());

        var push = await Json(await admin.PostAsJsonAsync("/api/netsuite/push", new { }));
        Assert.Equal("ok", push.GetProperty("outcome").GetString());
        var write = Assert.Single(ns.Fake.Writes);
        Assert.Equal("PUT", write.Method);
        Assert.Equal($"/services/rest/record/v1/inventoryAdjustment/eid:{queued.GetProperty("externalId").GetString()}", write.Path);
        Assert.Equal(-4, write.Body!["inventory"]!["items"]![0]!["adjustQtyBy"]!.GetValue<int>());
        Assert.Equal("5", write.Body!["inventory"]!["items"]![0]!["item"]!["id"]!.ToString());
        var outbox = await Json(await admin.GetAsync("/api/netsuite/outbox"));
        Assert.Equal("sent", outbox[0].GetProperty("status").GetString());
        // Once sent, the disposition can't be deleted in TORQD.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/ncr/{ncr}/mrb/{mrb}")).StatusCode);
    }

    [Fact]
    public async Task Wrong_certificate_is_refused_with_a_plain_reason_and_permissions_apply()
    {
        var admin = await ns.SetupAdminAsync();
        ns.Fake.Key.ImportFromPem(RSA.Create(3072).ExportPkcs8PrivateKeyPem()); // NetSuite now holds a different certificate
        var test = await Json(await admin.PostAsJsonAsync("/api/netsuite/test", new { }));
        Assert.False(test.GetProperty("ok").GetBoolean());
        Assert.Contains("invalid_client", test.GetProperty("error").GetString());

        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test NS viewer", permissions = new[] { "erp.view" } }));
        await admin.PostAsJsonAsync("/api/users", new { displayName = "Test NS", email = "ns.viewer@example.test", isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" });
        var viewer = ns.Client();
        await viewer.PostAsJsonAsync("/api/auth/login", new { email = "ns.viewer@example.test", password = "test-password-2" });
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/netsuite/status")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync("/api/netsuite/sync", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync("/api/netsuite/test", new { })).StatusCode);
    }

    [Fact]
    public async Task Not_configured_explains_what_is_missing()
    {
        var admin = await app.SetupAdminAsync();
        var status = await Json(await admin.GetAsync("/api/netsuite/status"));
        Assert.False(status.GetProperty("configured").GetBoolean());
        Assert.Contains("NetSuite__PrivateKeyPem", status.GetProperty("missing").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/netsuite/sync", new { })).StatusCode);
        var push = await Json(await admin.PostAsJsonAsync("/api/netsuite/push", new { }));
        Assert.Equal("skipped", push.GetProperty("outcome").GetString());
    }
}
