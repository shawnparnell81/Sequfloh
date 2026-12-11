using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace Torqd.Api.Erp;

/// <summary>
/// NetSuite SuiteTalk REST web services client.
/// - SuiteQL: POST /services/rest/query/v1/suiteql?limit=&amp;offset= with the required <c>Prefer: transient</c> header, bound
///   parameters for anything typed by a person, pages of up to 1000 rows (offset a multiple of limit), and NetSuite's
///   100,000 row ceiling respected.
/// - Records: /services/rest/record/v1/{type}[/{id} | /eid:{externalId}]. Creates answer 204 with the new record's URL in
///   Location. Upserts use PUT on eid:. <c>X-NetSuite-PropertyNameValidation: error</c> so a misspelled field fails loudly.
/// - Governance: 429 (concurrency limit, CONCURRENCY_LIMIT_EXCEEDED) and 5xx are retried with exponential backoff and jitter,
///   honouring Retry-After. A 401 gets one fresh token and one retry.
/// - Errors are read from NetSuite's format (status, o:errorDetails[].detail / o:errorCode) into <see cref="NetSuiteException"/>.
/// </summary>
public class NetSuiteClient(IOptions<NetSuiteOptions> options, IHttpClientFactory http, NetSuiteAuth auth, ILogger<NetSuiteClient> log)
{
    public const int PageSize = 1000;
    public const int SuiteQlMaxRows = 100_000;
    public const int MaxAttempts = 5;
    /// <summary>Tests set this to zero so retries don't wait.</summary>
    public static TimeSpan BaseDelay = TimeSpan.FromSeconds(1);

    NetSuiteOptions O => options.Value;

    /// <summary>Runs a SuiteQL query and pages through every row (up to <paramref name="maxRows"/>).</summary>
    public async Task<List<JsonObject>> QueryAsync(string suiteQl, IReadOnlyList<string>? parameters = null, int maxRows = SuiteQlMaxRows, CancellationToken ct = default)
    {
        var rows = new List<JsonObject>();
        var offset = 0;
        maxRows = Math.Min(maxRows, SuiteQlMaxRows);
        while (rows.Count < maxRows)
        {
            var body = new JsonObject { ["q"] = suiteQl };
            if (parameters is { Count: > 0 }) body["params"] = new JsonArray(parameters.Select(p => (JsonNode?)JsonValue.Create(p)).ToArray());
            using var res = await SendAsync(HttpMethod.Post, $"/services/rest/query/v1/suiteql?limit={PageSize}&offset={offset}", body, ct, transient: true);
            var page = JsonNode.Parse(await res.Content.ReadAsStringAsync(ct))!.AsObject();
            foreach (var item in page["items"]?.AsArray() ?? [])
                if (item is JsonObject o) { o.Remove("links"); rows.Add(o); }
            if (page["hasMore"]?.GetValue<bool>() != true) break;
            offset += PageSize;
            if (offset >= SuiteQlMaxRows) { log.LogWarning("NetSuite query reached the 100,000 row SuiteQL limit"); break; }
        }
        return rows.Count > maxRows ? rows[..maxRows] : rows;
    }

    public async Task<JsonObject> GetRecordAsync(string type, string id, CancellationToken ct = default)
    {
        using var res = await SendAsync(HttpMethod.Get, $"/services/rest/record/v1/{Seg(type)}/{Seg(id)}", null, ct);
        return JsonNode.Parse(await res.Content.ReadAsStringAsync(ct))!.AsObject();
    }

    /// <summary>Creates a record and returns its internal id (from the Location header of the 204 answer).</summary>
    public async Task<string> CreateRecordAsync(string type, JsonObject body, CancellationToken ct = default)
    {
        using var res = await SendAsync(HttpMethod.Post, $"/services/rest/record/v1/{Seg(type)}", body, ct);
        return IdFromLocation(res) ?? throw new NetSuiteException("NetSuite created the record but didn't say its id.", "NO_LOCATION");
    }

    /// <summary>Creates or updates by external id (PUT .../eid:{externalId}). Safe to repeat: a retry updates the same record
    /// instead of making a second one, which is how TORQD keeps write-backs from doubling up.</summary>
    public async Task<string?> UpsertByExternalIdAsync(string type, string externalId, JsonObject body, CancellationToken ct = default)
    {
        using var res = await SendAsync(HttpMethod.Put, $"/services/rest/record/v1/{Seg(type)}/eid:{Seg(externalId)}", body, ct);
        return IdFromLocation(res);
    }

    public async Task UpdateRecordAsync(string type, string id, JsonObject body, CancellationToken ct = default)
    {
        using var _ = await SendAsync(HttpMethod.Patch, $"/services/rest/record/v1/{Seg(type)}/{Seg(id)}", body, ct);
    }

    /// <summary>Signs in and runs a tiny query, to prove the connection, the role's permissions and the account ID.</summary>
    public async Task<JsonObject?> PingAsync(CancellationToken ct = default)
    {
        NetSuiteAuth.Reset();
        var rows = await QueryAsync("SELECT id, name FROM subsidiary WHERE ROWNUM <= 1", null, 1, ct);
        return rows.FirstOrDefault();
    }

    static string Seg(string s) => Uri.EscapeDataString(s.Trim());

    static string? IdFromLocation(HttpResponseMessage res)
    {
        var loc = res.Headers.Location?.ToString();
        if (string.IsNullOrEmpty(loc)) return null;
        var last = loc.TrimEnd('/').Split('/').Last();
        return last.StartsWith("eid:", StringComparison.Ordinal) ? null : Uri.UnescapeDataString(last);
    }

    async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, JsonObject? body, CancellationToken ct, bool transient = false)
    {
        var refreshed = false;
        for (var attempt = 1; ; attempt++)
        {
            var token = await auth.GetTokenAsync(ct);
            using var req = new HttpRequestMessage(method, O.BaseUrl + path);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (transient) req.Headers.TryAddWithoutValidation("Prefer", "transient");
            if (body is not null)
            {
                req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
                if (!transient) req.Headers.TryAddWithoutValidation("X-NetSuite-PropertyNameValidation", "error");
            }
            HttpResponseMessage res;
            try { res = await http.CreateClient("netsuite").SendAsync(req, ct); }
            catch (HttpRequestException e) when (attempt < MaxAttempts)
            {
                log.LogWarning(e, "NetSuite request failed, retrying (attempt {Attempt})", attempt);
                await Task.Delay(Backoff(attempt, null), ct);
                continue;
            }
            if (res.IsSuccessStatusCode) return res;

            var status = (int)res.StatusCode;
            var text = await res.Content.ReadAsStringAsync(ct);
            if (res.StatusCode == HttpStatusCode.Unauthorized && !refreshed)
            {
                refreshed = true;
                NetSuiteAuth.Reset();
                res.Dispose();
                continue;
            }
            var retryable = status == 429 || status >= 500;
            if (retryable && attempt < MaxAttempts)
            {
                var wait = Backoff(attempt, res.Headers.RetryAfter);
                log.LogWarning("NetSuite answered {Status}; retrying in {Wait} (attempt {Attempt})", status, wait, attempt);
                res.Dispose();
                await Task.Delay(wait, ct);
                continue;
            }
            res.Dispose();
            var (detail, code) = ParseError(text);
            throw new NetSuiteException(detail ?? $"NetSuite answered {status}.", code ?? (status == 429 ? "CONCURRENCY_LIMIT_EXCEEDED" : "HTTP_" + status), status);
        }
    }

    static TimeSpan Backoff(int attempt, RetryConditionHeaderValue? retryAfter)
    {
        if (retryAfter?.Delta is { } d) return d;
        if (BaseDelay == TimeSpan.Zero) return TimeSpan.Zero;
        var ms = BaseDelay.TotalMilliseconds * Math.Pow(2, attempt - 1);
        return TimeSpan.FromMilliseconds(Math.Min(30_000, ms) + Random.Shared.Next(0, 250));
    }

    /// <summary>Reads NetSuite's error body: { status, "o:errorDetails": [ { detail, "o:errorCode" } ] }.</summary>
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
