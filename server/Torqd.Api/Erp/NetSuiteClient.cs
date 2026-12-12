using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Torqd.Api.Erp;

/// <summary>
/// Reads NetSuite over SuiteTalk REST. SuiteQL is POST /services/rest/query/v1/suiteql with Prefer: transient,
/// limit at most 1000, and offset a multiple of limit, and stops at 100,000 rows. Record URLs use /services/rest/record/v1/.
/// This client does not create or update records.
/// </summary>
public class NetSuiteClient(IHttpClientFactory http, NetSuiteAuth auth, TimeProvider clock, ILogger<NetSuiteClient> log)
{
    public const int PageSize = 1000;
    public const int SuiteQlMaxRows = 100_000;
    public const int MaxAttempts = 5;
    public const string SuiteQlPath = "/services/rest/query/v1/suiteql";
    public const string RecordPath = "/services/rest/record/v1/";
    /// <summary>Tests set this to zero so retries do not wait.</summary>
    public static TimeSpan BaseDelay = TimeSpan.FromSeconds(1);

    /// <summary>Creates or updates by external id. Used only for the MRB write-back, and only after Enabled is on.</summary>
    public async Task<string?> UpsertByExternalIdAsync(NetSuiteOptions o, string type, string externalId, JsonObject body, CancellationToken ct = default)
    {
        using var res = await SendAsync(o, HttpMethod.Put, $"{RecordPath}{Uri.EscapeDataString(type.Trim())}/eid:{Uri.EscapeDataString(externalId.Trim())}", body, ct);
        var loc = res.Headers.Location?.ToString();
        if (string.IsNullOrEmpty(loc)) return null;
        var last = loc.TrimEnd('/').Split('/').Last();
        return last.StartsWith("eid:", StringComparison.Ordinal) ? null : Uri.UnescapeDataString(last);
    }

    public async Task<List<JsonObject>> QueryAsync(NetSuiteOptions o, string suiteQl, IReadOnlyList<string>? parameters = null, int maxRows = SuiteQlMaxRows, CancellationToken ct = default)
    {
        var rows = new List<JsonObject>();
        var offset = 0;
        maxRows = Math.Min(maxRows, SuiteQlMaxRows);
        while (rows.Count < maxRows)
        {
            if (offset >= SuiteQlMaxRows) { log.LogWarning("NetSuite query stopped at the 100,000 row SuiteQL limit."); break; }
            var body = new JsonObject { ["q"] = suiteQl };
            if (parameters is { Count: > 0 }) body["params"] = new JsonArray(parameters.Select(p => (JsonNode?)JsonValue.Create(p)).ToArray());
            using var res = await SendAsync(o, HttpMethod.Post, $"{SuiteQlPath}?limit={PageSize}&offset={offset}", body, ct, transient: true);
            var page = JsonNode.Parse(await res.Content.ReadAsStringAsync(ct))!.AsObject();
            foreach (var item in page["items"]?.AsArray() ?? [])
                if (item is JsonObject row) { row.Remove("links"); rows.Add(row); }
            if (page["hasMore"]?.GetValue<bool>() != true) break;
            offset += PageSize;
        }
        return rows.Count > maxRows ? rows[..maxRows] : rows;
    }

    /// <summary>
    /// Proves sign-in, then runs one small SuiteQL read. A token success followed by a 403 is reported as sign-in ok and read refused.
    /// </summary>
    public async Task<NetSuiteTestResult> TestAsync(NetSuiteOptions o, CancellationToken ct)
    {
        if (!o.Configured)
            return new NetSuiteTestResult(false, new NetSuiteStep(false, o.MissingMessage(), "NOT_CONFIGURED"), null);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(45));
        var token = limit.Token;
        var signedIn = false;
        try
        {
            if (o.IsM2M)
            {
                NetSuiteAuth.Reset();
                await auth.GetTokenAsync(o, token, forceNew: true);
                signedIn = true;
            }
            using var res = await SendAsync(o, HttpMethod.Post, $"{SuiteQlPath}?limit=1&offset=0", new JsonObject { ["q"] = "SELECT id FROM subsidiary" }, token, transient: true);
            signedIn = true;
            var text = await res.Content.ReadAsStringAsync(token);
            var count = 0;
            try { count = JsonNode.Parse(text)?["count"]?.GetValue<int>() ?? JsonNode.Parse(text)?["items"]?.AsArray().Count ?? 0; } catch (JsonException) { }
            var read = new NetSuiteStep(true, count > 0
                ? "SuiteQL ran and NetSuite returned a row."
                : "SuiteQL ran. NetSuite allowed the query and returned no rows.", null);
            var authStep = new NetSuiteStep(true, o.IsM2M
                ? "Signed in. NetSuite issued an access token."
                : "Signed in. NetSuite accepted the token-based signature.", null);
            return new NetSuiteTestResult(true, authStep, read);
        }
        catch (NetSuiteException e)
        {
            var authFailed = e.Code is "TOKEN_REFUSED" or "BAD_KEY" or "NOT_CONFIGURED" || (e.Status == 401 && !signedIn);
            if (authFailed)
                return new NetSuiteTestResult(false, new NetSuiteStep(false, e.Message, e.Code), null);
            var hint = e.Status is 400 or 403
                ? " Sign-in worked. The role may be missing a permission for this read (REST Web Services, the login permission for this sign-in method, SuiteAnalytics Workbook, or Subsidiaries at View)."
                : "";
            return new NetSuiteTestResult(false, new NetSuiteStep(true, o.IsM2M
                ? "Signed in. NetSuite issued an access token."
                : "Signed in. NetSuite accepted the token-based signature.", null),
                new NetSuiteStep(false, e.Message + hint, e.Code));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            var step = new NetSuiteStep(false, "NetSuite did not answer within 45 seconds.", "TIMEOUT");
            return signedIn
                ? new NetSuiteTestResult(false, new NetSuiteStep(true, "Signed in.", null), step)
                : new NetSuiteTestResult(false, step, null);
        }
    }

    async Task<HttpResponseMessage> SendAsync(NetSuiteOptions o, HttpMethod method, string path, JsonObject? body, CancellationToken ct, bool transient = false)
    {
        if (Demo.DemoMode.On()) throw new NetSuiteException("NetSuite calls are turned off in this demo.", "DEMO");
        var refreshed = false;
        for (var attempt = 1; ; attempt++)
        {
            var url = o.BaseUrl + path;
            using var req = new HttpRequestMessage(method, url);
            if (o.IsM2M)
            {
                var token = await auth.GetTokenAsync(o, ct);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }
            else
            {
                var header = NetSuiteTba.AuthorizationHeader(method.Method, url, o.Realm, o.ConsumerKey, o.ConsumerSecret, o.TokenId, o.TokenSecret, NetSuiteTba.NewNonce(), clock.GetUtcNow().ToUnixTimeSeconds().ToString());
                req.Headers.TryAddWithoutValidation("Authorization", header);
            }
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (transient) req.Headers.TryAddWithoutValidation("Prefer", "transient");
            if (body is not null)
            {
                req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
                if (!transient) req.Headers.TryAddWithoutValidation("X-NetSuite-PropertyNameValidation", "Error");
            }
            HttpResponseMessage res;
            try { res = await http.CreateClient("netsuite").SendAsync(req, ct); }
            catch (HttpRequestException e) when (attempt < MaxAttempts)
            {
                log.LogWarning("NetSuite request failed before an answer ({Reason}). Retrying attempt {Attempt}.", e.HttpRequestError, attempt);
                await Task.Delay(Backoff(attempt, null), ct);
                continue;
            }
            if (res.IsSuccessStatusCode) return res;

            var status = (int)res.StatusCode;
            var text = await res.Content.ReadAsStringAsync(ct);
            if (o.IsM2M && res.StatusCode == HttpStatusCode.Unauthorized && !refreshed)
            {
                refreshed = true;
                NetSuiteAuth.Reset();
                res.Dispose();
                continue;
            }
            var (detail, code) = ParseError(text);
            var retryable = status == 429 || status >= 500 || string.Equals(code, "CONCURRENCY_LIMIT_EXCEEDED", StringComparison.OrdinalIgnoreCase);
            if (retryable && attempt < MaxAttempts)
            {
                var wait = Backoff(attempt, res.Headers.RetryAfter);
                log.LogWarning("NetSuite answered {Status} {Code}. Retrying in {Wait} (attempt {Attempt}).", status, code ?? "CONCURRENCY_LIMIT_EXCEEDED", wait, attempt);
                res.Dispose();
                await Task.Delay(wait, ct);
                continue;
            }
            res.Dispose();
            throw new NetSuiteException(Plain(detail, code, status), code ?? (status == 429 ? "CONCURRENCY_LIMIT_EXCEEDED" : "HTTP_" + status), status);
        }
    }

    public static string Plain(string? detail, string? code, int status)
    {
        if (string.IsNullOrWhiteSpace(detail) && string.IsNullOrWhiteSpace(code)) return $"NetSuite answered {status}.";
        var text = string.IsNullOrWhiteSpace(detail) ? "the request was refused." : detail.Trim();
        return $"NetSuite said {code ?? status.ToString()}: {text}";
    }

    static TimeSpan Backoff(int attempt, RetryConditionHeaderValue? retryAfter)
    {
        if (retryAfter?.Delta is { } d && d > TimeSpan.Zero) return d > TimeSpan.FromSeconds(60) ? TimeSpan.FromSeconds(60) : d;
        if (BaseDelay == TimeSpan.Zero) return TimeSpan.Zero;
        var ms = BaseDelay.TotalMilliseconds * Math.Pow(2, attempt - 1);
        return TimeSpan.FromMilliseconds(Math.Min(30_000, ms) + Random.Shared.Next(0, 250));
    }

    /// <summary>Reads NetSuite's error body: status and o:errorDetails[].detail / o:errorCode.</summary>
    public static (string? Detail, string? Code) ParseError(string body)
    {
        try
        {
            var n = JsonNode.Parse(body);
            var first = n?["o:errorDetails"]?.AsArray().FirstOrDefault();
            var detail = first?["detail"]?.GetValue<string>() ?? n?["title"]?.GetValue<string>();
            var code = first?["o:errorCode"]?.GetValue<string>() ?? n?["o:errorCode"]?.GetValue<string>();
            return (detail, code);
        }
        catch (JsonException) { return (null, null); }
    }
}

public record NetSuiteStep(bool Ok, string Message, string? Code);
public record NetSuiteTestResult(bool Ok, NetSuiteStep Auth, NetSuiteStep? Read);
