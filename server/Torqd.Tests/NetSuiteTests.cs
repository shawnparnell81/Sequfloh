using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Torqd.Api.Data;
using Torqd.Api.Erp;

namespace Torqd.Tests;

/// <summary>Oracle's published TBA example (The Signature for Web Services and RESTlets) and the JWT claims (The Request Token Structure).</summary>
public class NetSuiteSigningTests
{
    const string ConsumerKey = "ef40afdd8abaac111b13825dd5e5e2ddddb44f86d5a0dd6dcf38c20aae6b67e4";
    const string ConsumerSecret = "d26ad321a4b2f23b0741c8d38392ce01c3e23e109df6c96eac6d099e9ab9e8b5";
    const string Token = "2b0ce516420110bcbd36b69e99196d1b7f6de3c6234c5afb799b73d87569f5cc";
    const string TokenSecret = "c29a677df7d5439a458c063654187e3d678d73aca8e3c9d8bea1478a3eb0d295";
    const string Nonce = "fjaLirsIcCGVZWzBX0pg";
    const string Timestamp = "1508242306";

    [Fact]
    public void Rest_signature_matches_the_published_example()
    {
        var url = "https://123456.suitetalk.api.netsuite.com/services/rest/record/v1/employee/40";
        var oauth = new Dictionary<string, string>
        {
            ["oauth_consumer_key"] = ConsumerKey, ["oauth_token"] = Token, ["oauth_nonce"] = Nonce,
            ["oauth_timestamp"] = Timestamp, ["oauth_signature_method"] = "HMAC-SHA256", ["oauth_version"] = "1.0",
        };
        Assert.Equal(
            "GET&https%3A%2F%2F123456.suitetalk.api.netsuite.com%2Fservices%2Frest%2Frecord%2Fv1%2Femployee%2F40&oauth_consumer_key%3Def40afdd8abaac111b13825dd5e5e2ddddb44f86d5a0dd6dcf38c20aae6b67e4%26oauth_nonce%3DfjaLirsIcCGVZWzBX0pg%26oauth_signature_method%3DHMAC-SHA256%26oauth_timestamp%3D1508242306%26oauth_token%3D2b0ce516420110bcbd36b69e99196d1b7f6de3c6234c5afb799b73d87569f5cc%26oauth_version%3D1.0",
            NetSuiteTba.BaseString("GET", url, oauth));
        var header = NetSuiteTba.AuthorizationHeader("GET", url, "123456", ConsumerKey, ConsumerSecret, Token, TokenSecret, Nonce, Timestamp);
        Assert.Equal("OAuth realm=\"123456\", oauth_token=\"2b0ce516420110bcbd36b69e99196d1b7f6de3c6234c5afb799b73d87569f5cc\", oauth_consumer_key=\"ef40afdd8abaac111b13825dd5e5e2ddddb44f86d5a0dd6dcf38c20aae6b67e4\", oauth_nonce=\"fjaLirsIcCGVZWzBX0pg\", oauth_timestamp=\"1508242306\", oauth_signature_method=\"HMAC-SHA256\", oauth_version=\"1.0\", oauth_signature=\"B5OIWznZ2YP0OB7VrJrGkYsTh%2B8H%2B5T9Hag%2Bo92q0zY%3D\"", header);
    }

    [Fact]
    public void Restlet_base_string_includes_script_and_deploy()
    {
        var url = "https://123456.restlets.api.netsuite.com/app/site/hosting/restlet.nl?script=6&deploy=1&customParam=someValue&testParam=someOtherValue";
        var oauth = new Dictionary<string, string>
        {
            ["oauth_consumer_key"] = ConsumerKey, ["oauth_token"] = Token, ["oauth_nonce"] = Nonce,
            ["oauth_timestamp"] = Timestamp, ["oauth_signature_method"] = "HMAC-SHA256", ["oauth_version"] = "1.0",
        };
        Assert.Equal(
            "POST&https%3A%2F%2F123456.restlets.api.netsuite.com%2Fapp%2Fsite%2Fhosting%2Frestlet.nl&customParam%3DsomeValue%26deploy%3D1%26oauth_consumer_key%3Def40afdd8abaac111b13825dd5e5e2ddddb44f86d5a0dd6dcf38c20aae6b67e4%26oauth_nonce%3DfjaLirsIcCGVZWzBX0pg%26oauth_signature_method%3DHMAC-SHA256%26oauth_timestamp%3D1508242306%26oauth_token%3D2b0ce516420110bcbd36b69e99196d1b7f6de3c6234c5afb799b73d87569f5cc%26oauth_version%3D1.0%26script%3D6%26testParam%3DsomeOtherValue",
            NetSuiteTba.BaseString("POST", url, oauth));
        var header = NetSuiteTba.AuthorizationHeader("POST", url, "123456", ConsumerKey, ConsumerSecret, Token, TokenSecret, Nonce, Timestamp);
        Assert.Contains("oauth_signature=\"%2BKK4SKNgz4ZiILGLwOMtfYlgcXSy1eis8ldE9X90azQ%3D\"", header);
        Assert.StartsWith("OAuth realm=\"123456\", oauth_consumer_key=", header);
    }

    [Fact]
    public void SuiteQl_query_parameters_are_in_the_base_string()
    {
        var url = "https://1234567-sb1.suitetalk.api.netsuite.com/services/rest/query/v1/suiteql?limit=1&offset=0";
        var oauth = new Dictionary<string, string> { ["oauth_nonce"] = "abc" };
        var basis = NetSuiteTba.BaseString("POST", url, oauth);
        Assert.Contains("limit%3D1", basis);
        Assert.Contains("offset%3D0", basis);
        Assert.Contains("1234567-sb1.suitetalk.api.netsuite.com", basis);
    }

    [Fact]
    public void Account_id_formatting_for_sandbox_and_production()
    {
        Assert.Equal("1234567-sb1", NetSuiteOptions.HostFor("1234567_SB1"));
        Assert.Equal("1234567_SB1", NetSuiteOptions.RealmFor("1234567-sb1"));
        Assert.Equal("1234567", NetSuiteOptions.HostFor("1234567"));
        Assert.Equal("1234567_RP", NetSuiteOptions.RealmFor("1234567_RP"));
        var sandbox = new NetSuiteOptions { AccountId = "1234567_SB1", RestletScriptId = "6", RestletDeployId = "1" };
        Assert.Equal("https://1234567-sb1.suitetalk.api.netsuite.com/services/rest/auth/oauth2/v1/token", sandbox.TokenUrl);
        Assert.Equal("https://1234567-sb1.restlets.api.netsuite.com/app/site/hosting/restlet.nl?script=6&deploy=1", sandbox.RestletUrl);
        Assert.Equal("https://1234567.suitetalk.api.netsuite.com", new NetSuiteOptions { AccountId = "1234567" }.BaseUrl);
    }

    [Fact]
    public void Jwt_header_and_claims_match_the_client_credentials_flow()
    {
        using var rsa = RSA.Create(4096);
        var o = new NetSuiteOptions { AccountId = "1234567_SB1", ClientId = "cid", CertificateId = "kid-1", PrivateKeyPem = rsa.ExportPkcs8PrivateKeyPem(), Scope = "rest_webservices, restlets" };
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var jwt = NetSuiteAuth.CreateAssertion(o, now);
        var parts = jwt.Split('.');
        var head = JsonNode.Parse(Dec(parts[0]))!.AsObject();
        var body = JsonNode.Parse(Dec(parts[1]))!.AsObject();
        Assert.Equal(new[] { "alg", "kid", "typ" }, head.Select(p => p.Key).Order().ToArray());
        Assert.Equal("JWT", head["typ"]!.ToString());
        Assert.Equal("PS256", head["alg"]!.ToString());
        Assert.DoesNotContain("RS256", jwt);
        Assert.Equal("kid-1", head["kid"]!.ToString());
        Assert.Equal(new[] { "aud", "exp", "iat", "iss", "scope" }, body.Select(p => p.Key).Order().ToArray());
        Assert.Equal("cid", body["iss"]!.ToString());
        Assert.Equal("rest_webservices,restlets", body["scope"]!.ToString());
        Assert.Equal("https://1234567-sb1.suitetalk.api.netsuite.com/services/rest/auth/oauth2/v1/token", body["aud"]!.ToString());
        Assert.Equal(300, body["exp"]!.GetValue<long>() - body["iat"]!.GetValue<long>());
        Assert.True(body["exp"]!.GetValue<long>() - body["iat"]!.GetValue<long>() < 3600);
        using var small = RSA.Create(2048);
        var e = Assert.Throws<NetSuiteException>(() => NetSuiteAuth.CreateAssertion(new NetSuiteOptions { AccountId = "1", ClientId = "c", CertificateId = "k", PrivateKeyPem = small.ExportPkcs8PrivateKeyPem(), Scope = "rest_webservices" }, now));
        Assert.Contains("3072 or 4096", e.Message);
        Assert.Equal("ES256", Alg(ECCurve.NamedCurves.nistP256, now));
        Assert.Equal("ES384", Alg(ECCurve.NamedCurves.nistP384, now));
        Assert.Equal("ES512", Alg(ECCurve.NamedCurves.nistP521, now));
    }

    static string Alg(ECCurve curve, DateTimeOffset now)
    {
        using var ec = ECDsa.Create(curve);
        var jwt = NetSuiteAuth.CreateAssertion(new NetSuiteOptions { AccountId = "1", ClientId = "c", CertificateId = "k", PrivateKeyPem = ec.ExportPkcs8PrivateKeyPem(), Scope = "rest_webservices" }, now);
        return JsonNode.Parse(Dec(jwt.Split('.')[0]))!["alg"]!.ToString();
    }

    static string Dec(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        return Encoding.UTF8.GetString(Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=')));
    }
}

/// <summary>A stand-in for NetSuite. It checks the token request and the TBA header the way the published examples do, and never leaves the process.</summary>
public class FakeNetSuite : HttpMessageHandler
{
    public RSA Key { get; } = RSA.Create(3072);
    public const string Account = "1234567_SB1";
    public const string ClientId = "test-client-id-abcde";
    public const string CertId = "test-cert-id-98765";
    public const string ConsumerKey = "consumer-key-abcde";
    public const string ConsumerSecret = "consumer-secret-zzzz";
    public const string TokenId = "token-id-abcde";
    public const string TokenSecret = "token-secret-zzzz";
    public const string Base = "https://1234567-sb1.suitetalk.api.netsuite.com";
    public int TokenCalls, QueryCalls, Throttle;
    public bool RejectToken, PermissionDenied;
    public List<int> Offsets { get; } = [];
    public List<string> Queries { get; } = [];
    public List<string> Urls { get; } = [];
    public string? LastScope { get; private set; }
    public List<JsonObject> Items { get; set; } = [];

    static byte[] B64(string s) { s = s.Replace('-', '+').Replace('_', '/'); return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=')); }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
    {
        var url = req.RequestUri!.ToString();
        if (!url.StartsWith(Base, StringComparison.Ordinal)) return Err(404, "wrong host " + req.RequestUri.Host, "WRONG_HOST");
        var path = req.RequestUri.AbsolutePath;
        if (path == "/services/rest/auth/oauth2/v1/token")
        {
            TokenCalls++;
            if (RejectToken) return Json(400, new JsonObject { ["error"] = "invalid_client" });
            var form = (await req.Content!.ReadAsStringAsync(ct)).Split('&').Select(p => p.Split('=')).ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p[1]));
            if (form.GetValueOrDefault("grant_type") != "client_credentials") return Json(400, new JsonObject { ["error"] = "unsupported_grant_type" });
            if (form.GetValueOrDefault("client_assertion_type") != NetSuiteAuth.ClientAssertionType) return Json(400, new JsonObject { ["error"] = "invalid_request" });
            var parts = form["client_assertion"].Split('.');
            var head = JsonNode.Parse(B64(parts[0]))!;
            var body = JsonNode.Parse(B64(parts[1]))!;
            var ok = Key.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), B64(parts[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
            if (!ok || head["alg"]?.ToString() != "PS256" || head["kid"]?.ToString() != CertId || body["iss"]?.ToString() != ClientId) return Json(400, new JsonObject { ["error"] = "invalid_client" });
            if (body["aud"]?.ToString() != Base + "/services/rest/auth/oauth2/v1/token") return Json(400, new JsonObject { ["error"] = "invalid_grant" });
            var exp = body["exp"]!.GetValue<long>() - body["iat"]!.GetValue<long>();
            if (exp <= 0 || exp >= 3600) return Json(400, new JsonObject { ["error"] = "invalid_grant" });
            if (body["jti"] is not null) return Json(400, new JsonObject { ["error"] = "invalid_request" });
            LastScope = body["scope"]?.ToString();
            return Json(200, new JsonObject { ["access_token"] = "fake-access-token", ["expires_in"] = 3600, ["token_type"] = "bearer" });
        }
        var auth = req.Headers.TryGetValues("Authorization", out var values) ? values.Single() : "";
        if (auth.StartsWith("OAuth ", StringComparison.Ordinal))
        {
            var map = auth["OAuth ".Length..].Split(", ").Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => p[1].Trim('"'));
            var expected = NetSuiteTba.AuthorizationHeader(req.Method.Method, url, NetSuiteOptions.RealmFor(Account), ConsumerKey, ConsumerSecret, TokenId, TokenSecret, Uri.UnescapeDataString(map["oauth_nonce"]), map["oauth_timestamp"]);
            if (auth != expected || map["realm"] != NetSuiteOptions.RealmFor(Account)) return Err(401, "Invalid login attempt.", "INVALID_LOGIN");
        }
        else if (auth != "Bearer fake-access-token") return Err(401, "Invalid login attempt.", "INVALID_LOGIN");
        if (path == "/services/rest/query/v1/suiteql")
        {
            QueryCalls++;
            Urls.Add(url);
            if (!req.Headers.TryGetValues("Prefer", out var prefer) || !prefer.Contains("transient")) return Err(400, "Prefer: transient is required", "INVALID_HEADER");
            var qs = System.Web.HttpUtility.ParseQueryString(req.RequestUri.Query);
            var limit = int.Parse(qs["limit"]!); var offset = int.Parse(qs["offset"]!);
            if (limit is < 1 or > 1000 || offset % limit != 0) return Err(400, "bad paging", "INVALID_PARAMETER");
            var q = JsonNode.Parse(await req.Content!.ReadAsStringAsync(ct))!["q"]!.ToString();
            Queries.Add(q);
            if (PermissionDenied) return Err(403, "You do not have permission to perform this action.", "INSUFFICIENT_PERMISSION");
            if (Throttle > 0) { Throttle--; return Err(429, "Concurrent request limit exceeded. Request blocked.", "CONCURRENCY_LIMIT_EXCEEDED"); }
            Offsets.Add(offset);
            var page = Items.Skip(offset).Take(limit).Select(o => (JsonNode)o.DeepClone()).ToArray();
            if (Items.Count == 0) page = [new JsonObject { ["id"] = "1" }];
            return Json(200, new JsonObject { ["items"] = new JsonArray(page), ["hasMore"] = Items.Count > 0 && offset + limit < Items.Count, ["count"] = page.Length, ["offset"] = offset });
        }
        if (req.Method != HttpMethod.Get) return Err(403, "This stand-in does not accept writes.", "UNEXPECTED_WRITE");
        return Err(404, "Record does not exist.", "NONEXISTENT_ID");
    }

    static HttpResponseMessage Json(int status, JsonObject o) => new((HttpStatusCode)status) { Content = new StringContent(o.ToJsonString(), Encoding.UTF8, "application/json") };
    static HttpResponseMessage Err(int status, string detail, string code) =>
        Json(status, new JsonObject { ["status"] = status, ["o:errorDetails"] = new JsonArray(new JsonObject { ["detail"] = detail, ["o:errorCode"] = code }) });

    public string PrivatePem() => Key.ExportPkcs8PrivateKeyPem();
}

public class NetSuiteApp : TestApp
{
    public FakeNetSuite Fake { get; } = new();
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureServices(s => s.AddHttpClient("netsuite").ConfigurePrimaryHttpMessageHandler(() => Fake));
    }
}

[Collection("db")]
public class NetSuiteConnectionTests(TestApp app) : IAsyncLifetime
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

    object Profile(string auth, bool enabled = false, bool restlets = false, string script = "", string deploy = "") => new
    {
        profile = "sandbox", enabled, accountId = FakeNetSuite.Account, authMethod = auth,
        scopeRestWebServices = true, scopeRestlets = restlets, restletScriptId = script, restletDeployId = deploy,
        clientId = auth == "m2m" ? FakeNetSuite.ClientId : "", certificateId = auth == "m2m" ? FakeNetSuite.CertId : "",
        privateKeyPem = auth == "m2m" ? ns.Fake.PrivatePem() : "",
        consumerKey = auth == "tba" ? FakeNetSuite.ConsumerKey : "", consumerSecret = auth == "tba" ? FakeNetSuite.ConsumerSecret : "",
        tokenId = auth == "tba" ? FakeNetSuite.TokenId : "", tokenSecret = auth == "tba" ? FakeNetSuite.TokenSecret : "",
    };

    async Task<HttpResponseMessage> Save(HttpClient admin, string auth, bool enabled = false, bool restlets = false, string script = "", string deploy = "") =>
        await admin.PutAsJsonAsync("/api/netsuite/settings", new { profile = Profile(auth, enabled, restlets, script, deploy) });

    [Fact]
    public async Task Enabled_starts_off_and_secrets_are_not_returned_or_stored_in_clear()
    {
        var admin = await ns.SetupAdminAsync();
        var before = await Json(await admin.GetAsync("/api/netsuite/settings"));
        Assert.Equal(JsonValueKind.Null, before.GetProperty("active").ValueKind);
        Assert.All(before.GetProperty("profiles").EnumerateArray(), p => Assert.False(p.GetProperty("enabled").GetBoolean()));

        var saved = await Json(await Save(admin, "m2m", enabled: false));
        var raw = saved.GetRawText();
        Assert.DoesNotContain(FakeNetSuite.ClientId, raw);
        Assert.DoesNotContain("PRIVATE KEY", raw);
        Assert.Contains("••••", raw);
        var sandbox = saved.GetProperty("profiles").EnumerateArray().Single(p => p.GetProperty("profile").GetString() == "sandbox");
        Assert.False(sandbox.GetProperty("enabled").GetBoolean());
        Assert.True(sandbox.GetProperty("hasPrivateKey").GetBoolean());
        Assert.Equal("https://1234567-sb1.suitetalk.api.netsuite.com", sandbox.GetProperty("suiteTalkHost").GetString());
        Assert.Equal(0, ns.Fake.TokenCalls);

        using var scope = ns.Services.CreateScope();
        var row = scope.ServiceProvider.GetRequiredService<TorqdDb>().NetSuiteProfiles.Single();
        Assert.DoesNotContain(FakeNetSuite.ClientId, row.Secrets);
        Assert.DoesNotContain("PRIVATE KEY", row.Secrets);
        Assert.False(row.Enabled);
        Assert.False(row.IsActive);
        (await admin.PutAsJsonAsync("/api/netsuite/active", new { profile = "production" })).EnsureSuccessStatusCode();
        var afterActive = await Json(await admin.GetAsync("/api/netsuite/settings"));
        Assert.Equal("production", afterActive.GetProperty("active").GetString());
        (await Save(admin, "m2m")).EnsureSuccessStatusCode();
        var still = await Json(await admin.GetAsync("/api/netsuite/settings"));
        Assert.Equal("production", still.GetProperty("active").GetString());
    }

    [Fact]
    public async Task A_settings_admin_sees_netsuite_without_a_stored_erp_permission()
    {
        var admin = await app.SetupAdminAsync();
        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test settings only", permissions = new[] { "settings.manage" } }));
        await admin.PostAsJsonAsync("/api/users", new { displayName = "Test Settings", email = "settings.only@example.test", isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" });
        var user = app.Client();
        await user.PostAsJsonAsync("/api/auth/login", new { email = "settings.only@example.test", password = "test-password-2" });
        var me = await Json(await user.GetAsync("/api/me"));
        var perms = me.GetProperty("permissions").EnumerateArray().Select(x => x.GetString()).ToHashSet();
        Assert.Contains("settings.manage", perms);
        Assert.DoesNotContain("erp.view", perms);
        Assert.DoesNotContain("erp.manage", perms);
        Assert.Equal(HttpStatusCode.OK, (await user.GetAsync("/api/netsuite/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await user.PostAsJsonAsync("/api/netsuite/test", new { profile = "sandbox" })).StatusCode);

        var rolesOnly = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test roles only", permissions = new[] { "roles.manage" } }));
        await admin.PostAsJsonAsync("/api/users", new { displayName = "Test Roles", email = "roles.only@example.test", isActive = true, roleIds = new[] { rolesOnly.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" });
        var rolesUser = app.Client();
        await rolesUser.PostAsJsonAsync("/api/auth/login", new { email = "roles.only@example.test", password = "test-password-2" });
        Assert.Equal(HttpStatusCode.OK, (await rolesUser.GetAsync("/api/netsuite/settings")).StatusCode);

        var plain = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test floor only", permissions = new[] { "wo.view" } }));
        await admin.PostAsJsonAsync("/api/users", new { displayName = "Test Floor", email = "floor.only@example.test", isActive = true, roleIds = new[] { plain.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" });
        var other = app.Client();
        await other.PostAsJsonAsync("/api/auth/login", new { email = "floor.only@example.test", password = "test-password-2" });
        var otherMe = await Json(await other.GetAsync("/api/me"));
        Assert.DoesNotContain("erp.view", otherMe.GetProperty("permissions").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync("/api/netsuite/settings")).StatusCode);
    }

    [Fact]
    public async Task Test_reports_sign_in_and_a_refused_read_separately()
    {
        var admin = await ns.SetupAdminAsync();
        var missing = await Json(await admin.PostAsJsonAsync("/api/netsuite/test", new { profile = "sandbox" }));
        Assert.False(missing.GetProperty("auth").GetProperty("ok").GetBoolean());
        Assert.Equal(JsonValueKind.Null, missing.GetProperty("read").ValueKind);
        Assert.Equal(0, ns.Fake.TokenCalls);

        await Save(admin, "m2m", enabled: true, restlets: true);
        ns.Fake.PermissionDenied = true;
        var denied = await Json(await admin.PostAsJsonAsync("/api/netsuite/test", new { profile = "sandbox" }));
        Assert.False(denied.GetProperty("ok").GetBoolean());
        Assert.True(denied.GetProperty("auth").GetProperty("ok").GetBoolean());
        Assert.False(denied.GetProperty("read").GetProperty("ok").GetBoolean());
        Assert.Equal("INSUFFICIENT_PERMISSION", denied.GetProperty("read").GetProperty("code").GetString());
        Assert.Contains("Sign-in worked", denied.GetProperty("read").GetProperty("message").GetString());
        Assert.Equal("restlets,rest_webservices", ns.Fake.LastScope);
        Assert.Equal("SELECT id FROM subsidiary", Assert.Single(ns.Fake.Queries));
        Assert.Contains(ns.Fake.Urls, u => u.Contains("/services/rest/query/v1/suiteql?limit=1&offset=0"));

        ns.Fake.PermissionDenied = false;
        ns.Fake.RejectToken = true;
        ns.Fake.Queries.Clear();
        var bad = await Json(await admin.PostAsJsonAsync("/api/netsuite/test", new { profile = "sandbox" }));
        Assert.False(bad.GetProperty("auth").GetProperty("ok").GetBoolean());
        Assert.Contains("invalid_client", bad.GetProperty("auth").GetProperty("message").GetString());
        Assert.Equal(JsonValueKind.Null, bad.GetProperty("read").ValueKind);
        Assert.Empty(ns.Fake.Queries);
    }

    [Fact]
    public async Task Tba_test_signs_the_suiteql_call_and_retries_429()
    {
        var admin = await ns.SetupAdminAsync();
        await Save(admin, "tba", enabled: true, script: "6", deploy: "1");
        var saved = await Json(await admin.GetAsync("/api/netsuite/settings"));
        var sandbox = saved.GetProperty("profiles").EnumerateArray().Single(p => p.GetProperty("profile").GetString() == "sandbox");
        Assert.Equal("https://1234567-sb1.restlets.api.netsuite.com/app/site/hosting/restlet.nl?script=6&deploy=1", sandbox.GetProperty("restletUrl").GetString());
        Assert.DoesNotContain(FakeNetSuite.ConsumerSecret, saved.GetRawText());
        Assert.DoesNotContain(FakeNetSuite.TokenSecret, saved.GetRawText());

        ns.Fake.Throttle = 2;
        var ok = await Json(await admin.PostAsJsonAsync("/api/netsuite/test", new { profile = "sandbox" }));
        Assert.True(ok.GetProperty("ok").GetBoolean(), ok.GetRawText());
        Assert.True(ok.GetProperty("auth").GetProperty("ok").GetBoolean());
        Assert.True(ok.GetProperty("read").GetProperty("ok").GetBoolean());
        Assert.Equal(0, ns.Fake.TokenCalls);
        Assert.Equal(3, ns.Fake.QueryCalls);
        Assert.Equal("https://1234567-sb1.suitetalk.api.netsuite.com", FakeNetSuite.Base);
    }

    [Fact]
    public async Task Nothing_syncs_and_no_inventory_record_is_created()
    {
        var admin = await ns.SetupAdminAsync();
        await Save(admin, "m2m", enabled: false);
        var test = await Json(await admin.PostAsJsonAsync("/api/netsuite/test", new { profile = "sandbox" }));
        Assert.False(test.GetProperty("auth").GetProperty("ok").GetBoolean());
        Assert.Equal("NOT_ENABLED", test.GetProperty("auth").GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/netsuite/sync", new { full = true, profile = "sandbox" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/netsuite/push", new { profile = "sandbox" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/ncr/{Guid.NewGuid()}/mrb/{Guid.NewGuid()}/netsuite", new { })).StatusCode);
        Assert.Equal(0, ns.Fake.QueryCalls);
        Assert.Equal(0, ns.Fake.TokenCalls);
        await Save(admin, "m2m", enabled: true);
        var pull = await admin.PostAsJsonAsync("/api/netsuite/sync", new { full = true, profile = "sandbox" });
        Assert.Equal(HttpStatusCode.OK, pull.StatusCode);
        Assert.True(ns.Fake.QueryCalls >= 4);
        Assert.Equal(1, ns.Fake.TokenCalls);
    }

    [Fact]
    public async Task Paging_stops_at_one_thousand_rows_a_page()
    {
        var admin = await ns.SetupAdminAsync();
        await Save(admin, "m2m");
        ns.Fake.Items = Enumerable.Range(1, 2500).Select(i => new JsonObject { ["id"] = i.ToString() }).ToList();
        using var scope = ns.Services.CreateScope();
        var client = scope.ServiceProvider.GetRequiredService<NetSuiteClient>();
        var o = (await scope.ServiceProvider.GetRequiredService<NetSuiteSettingsStore>().LoadAsync("sandbox"))!;
        var rows = await client.QueryAsync(o, "SELECT id FROM item");
        Assert.Equal(2500, rows.Count);
        Assert.Equal(new[] { 0, 1000, 2000 }, ns.Fake.Offsets);
        Assert.Equal(1, ns.Fake.TokenCalls);
    }

    [Fact]
    public async Task Generated_certificate_is_public_only_and_within_two_years()
    {
        var admin = await ns.SetupAdminAsync();
        var gen = await Json(await admin.PostAsJsonAsync("/api/netsuite/certificate", new { profile = "sandbox", kind = "rsa4096" }));
        var pem = gen.GetProperty("pem").GetString()!;
        Assert.StartsWith("-----BEGIN CERTIFICATE-----", pem);
        Assert.DoesNotContain("PRIVATE KEY", pem);
        using var cert = X509Certificate2.CreateFromPem(pem);
        Assert.Equal(4096, cert.GetRSAPublicKey()!.KeySize);
        Assert.InRange((cert.NotAfter.ToUniversalTime() - cert.NotBefore.ToUniversalTime()).TotalDays, 1, 731);
        var settings = await Json(await admin.GetAsync("/api/netsuite/settings"));
        Assert.DoesNotContain("PRIVATE KEY", settings.GetRawText());
        var file = await admin.GetAsync("/api/netsuite/certificate?profile=sandbox");
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.DoesNotContain("PRIVATE KEY", await file.Content.ReadAsStringAsync());

        var role = await Json(await admin.PostAsJsonAsync("/api/roles", new { name = "Test NS viewer", permissions = new[] { "erp.view" } }));
        await admin.PostAsJsonAsync("/api/users", new { displayName = "Test NS", email = "ns.viewer@example.test", isActive = true, roleIds = new[] { role.GetProperty("id").GetGuid() }, mustChangePassword = false, password = "test-password-2" });
        var viewer = ns.Client();
        await viewer.PostAsJsonAsync("/api/auth/login", new { email = "ns.viewer@example.test", password = "test-password-2" });
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync("/api/netsuite/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync("/api/netsuite/test", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PutAsJsonAsync("/api/netsuite/settings", new { active = "sandbox", profile = Profile("m2m") })).StatusCode);
    }

    [Fact]
    public async Task A_new_certificate_clears_the_old_certificate_id_and_a_pasted_certificate_must_match_the_key()
    {
        var admin = await ns.SetupAdminAsync();
        (await Save(admin, "m2m")).EnsureSuccessStatusCode();
        var gen = await Json(await admin.PostAsJsonAsync("/api/netsuite/certificate", new { profile = "sandbox", kind = "p256" }));
        Assert.True(gen.GetProperty("certificateIdCleared").GetBoolean());
        var after = await Json(await admin.GetAsync("/api/netsuite/settings"));
        var sandbox = after.GetProperty("profiles").EnumerateArray().Single(p => p.GetProperty("profile").GetString() == "sandbox");
        Assert.Equal(JsonValueKind.Null, sandbox.GetProperty("certificateIdMask").ValueKind);

        using var leaf = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var leafPem = CertPem(leaf, "CN=Leaf");
        var otherPem = CertPem(other, "CN=Other");
        var mismatch = await admin.PutAsJsonAsync("/api/netsuite/settings", new { active = "sandbox", profile = WithKey(otherPem + leaf.ExportPkcs8PrivateKeyPem()) });
        Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);
        var matched = await admin.PutAsJsonAsync("/api/netsuite/settings", new { active = "sandbox", profile = WithKey(otherPem + leafPem + leaf.ExportPkcs8PrivateKeyPem()) });
        Assert.Equal(HttpStatusCode.OK, matched.StatusCode);
        var downloaded = await (await admin.GetAsync("/api/netsuite/certificate?profile=sandbox")).Content.ReadAsStringAsync();
        using var saved = X509Certificate2.CreateFromPem(downloaded);
        Assert.Equal(Convert.ToHexString(leaf.ExportSubjectPublicKeyInfo()), Convert.ToHexString(saved.GetECDsaPublicKey()!.ExportSubjectPublicKeyInfo()));
    }

    static string CertPem(ECDsa key, string subject)
    {
        var req = new CertificateRequest(subject, key, HashAlgorithmName.SHA256);
        using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(30));
        return cert.ExportCertificatePem();
    }

    object WithKey(string pem) => new
    {
        profile = "sandbox", enabled = false, accountId = FakeNetSuite.Account, authMethod = "m2m",
        scopeRestWebServices = true, scopeRestlets = false, restletScriptId = "", restletDeployId = "",
        clientId = FakeNetSuite.ClientId, certificateId = "", privateKeyPem = pem,
        consumerKey = "", consumerSecret = "", tokenId = "", tokenSecret = "",
    };
}
