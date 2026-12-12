using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Torqd.Api.Erp;

/// <summary>
/// OAuth 2.0 client credentials (machine to machine). The client assertion is a JWT signed PS256, PS384, PS512,
/// ES256, ES384, or ES512. RS256 is not used. The access token is cached until five minutes before it expires.
/// </summary>
public class NetSuiteAuth(IHttpClientFactory http, TimeProvider clock, ILogger<NetSuiteAuth> log)
{
    public const string ClientAssertionType = "urn:ietf:params:oauth:client-assertion-type:jwt-bearer";
    static readonly SemaphoreSlim Gate = new(1, 1);
    static string? _token;
    static DateTimeOffset _expires;
    static string? _for;

    /// <summary>Creates the client assertion. The payload is only iss, scope, aud, iat, and exp.</summary>
    public static string CreateAssertion(NetSuiteOptions o, DateTimeOffset now)
    {
        var (alg, signer) = SignerFor(o.PrivateKeyPem);
        var header = new Dictionary<string, object> { ["typ"] = "JWT", ["alg"] = alg, ["kid"] = o.CertificateId.Trim() };
        var iat = now.ToUnixTimeSeconds();
        var scope = string.Join(',', o.Scope.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        var payload = new Dictionary<string, object>
        {
            ["iss"] = o.ClientId.Trim(),
            ["scope"] = scope,
            ["aud"] = o.TokenUrl,
            ["iat"] = iat,
            // exp must be less than 60 minutes after iat.
            ["exp"] = iat + 300,
        };
        var head = B64(JsonSerializer.SerializeToUtf8Bytes(header));
        var body = B64(JsonSerializer.SerializeToUtf8Bytes(payload));
        var signingInput = Encoding.ASCII.GetBytes($"{head}.{body}");
        return $"{head}.{body}.{B64(signer(signingInput))}";
    }

    /// <summary>
    /// RSA keys sign PS256 (RSA-PSS with SHA-256). EC keys sign ES256, ES384, or ES512 from the curve size.
    /// The JWT algorithm RS256 is not produced.
    /// </summary>
    static (string Alg, Func<byte[], byte[]> Sign) SignerFor(string pem)
    {
        if (string.IsNullOrWhiteSpace(pem)) throw new NetSuiteException("The NetSuite private key is not set.", "NOT_CONFIGURED");
        pem = pem.Replace("\\n", "\n").Trim();
        if (pem.Contains("EC PRIVATE KEY", StringComparison.Ordinal) || TryEc(pem) is not null)
        {
            var ec = ECDsa.Create();
            ec.ImportFromPem(pem);
            var (alg, hash) = ec.KeySize switch
            {
                256 => ("ES256", HashAlgorithmName.SHA256),
                384 => ("ES384", HashAlgorithmName.SHA384),
                521 => ("ES512", HashAlgorithmName.SHA512),
                _ => throw new NetSuiteException($"NetSuite accepts EC keys of 256, 384, or 521 bits. This key is {ec.KeySize}.", "BAD_KEY"),
            };
            return (alg, data => ec.SignData(data, hash, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        }
        var rsa = RSA.Create();
        try { rsa.ImportFromPem(pem); }
        catch (Exception e) when (e is ArgumentException or CryptographicException)
        { throw new NetSuiteException("The private key could not be read. Paste the PEM private key that matches the certificate uploaded in NetSuite.", "BAD_KEY"); }
        if (rsa.KeySize is not (3072 or 4096))
            throw new NetSuiteException($"NetSuite accepts RSA keys of 3072 or 4096 bits. This key is {rsa.KeySize}.", "BAD_KEY");
        return ("PS256", data => rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pss));
    }

    static ECDsa? TryEc(string pem)
    {
        if (!pem.Contains("PRIVATE KEY", StringComparison.Ordinal)) return null;
        try { var ec = ECDsa.Create(); ec.ImportFromPem(pem); return ec; } catch { return null; }
    }

    static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public async Task<string> GetTokenAsync(NetSuiteOptions o, CancellationToken ct, bool forceNew = false)
    {
        if (Demo.DemoMode.On()) throw new NetSuiteException("NetSuite calls are turned off in this demo.", "DEMO");
        if (!o.Configured || !o.IsM2M) throw new NetSuiteException("NetSuite machine-to-machine sign-in is not filled in.", "NOT_CONFIGURED");
        var key = o.Realm + "\n" + o.ClientId + "\n" + o.CertificateId + "\n" + o.Scope;
        var now = clock.GetUtcNow();
        if (!forceNew && _token is not null && _for == key && now < _expires) return _token;
        await Gate.WaitAsync(ct);
        try
        {
            now = clock.GetUtcNow();
            if (!forceNew && _token is not null && _for == key && now < _expires) return _token;
            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_assertion_type"] = ClientAssertionType,
                ["client_assertion"] = CreateAssertion(o, now),
            });
            using var res = await http.CreateClient("netsuite").PostAsync(o.TokenUrl, form, ct);
            var text = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode)
            {
                var (message, code) = TokenError(text, (int)res.StatusCode);
                log.LogWarning("NetSuite token request was refused ({Code}).", code ?? res.StatusCode.ToString());
                throw new NetSuiteException(message, "TOKEN_REFUSED", (int)res.StatusCode);
            }
            using var doc = JsonDocument.Parse(text);
            _token = doc.RootElement.GetProperty("access_token").GetString();
            var life = doc.RootElement.TryGetProperty("expires_in", out var ei) && ei.TryGetInt32(out var s) ? s : 3600;
            _expires = now.AddSeconds(Math.Max(60, life - 300));
            _for = key;
            return _token!;
        }
        finally { Gate.Release(); }
    }

    public static void Reset() { _token = null; _expires = default; _for = null; }

    /// <summary>Explains an OAuth token error. The assertion and the private key are not included.</summary>
    public static (string Message, string? Code) TokenError(string body, int status)
    {
        string? code = null;
        string? description = null;
        try
        {
            using var d = JsonDocument.Parse(body);
            code = d.RootElement.TryGetProperty("error", out var e) ? e.GetString() : null;
            description = d.RootElement.TryGetProperty("error_description", out var ed) ? ed.GetString() : null;
        }
        catch { /* the body was not JSON */ }
        var plain = code switch
        {
            "invalid_client" => "NetSuite refused the sign-in (invalid_client). Check the client ID, the certificate ID, and that the certificate is mapped to this integration, entity, and role.",
            "invalid_grant" => "NetSuite refused the sign-in (invalid_grant). The certificate may be expired or revoked, or the server clock may be wrong.",
            "unauthorized_client" => "NetSuite refused the sign-in (unauthorized_client). On the integration record, tick Client Credentials (Machine to Machine) Grant.",
            "invalid_scope" => "NetSuite refused the sign-in (invalid_scope). On the integration record, tick the same scopes chosen here (REST Web Services, RESTlets, or both).",
            _ => $"NetSuite refused the sign-in ({status}{(code is null ? "" : ", " + code)}).",
        };
        if (!string.IsNullOrWhiteSpace(description) && description.Length < 300 && !description.Contains("PRIVATE", StringComparison.OrdinalIgnoreCase))
            plain += " " + description.Trim();
        return (plain, code);
    }
}

public class NetSuiteException(string message, string code, int status = 0) : Exception(message)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}
