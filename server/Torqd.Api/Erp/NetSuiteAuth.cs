using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Torqd.Api.Erp;

/// <summary>
/// Builds the signed JWT client assertion and exchanges it for an access token (NetSuite OAuth 2.0 client credentials flow).
/// The token lasts 60 minutes (expires_in 3600); it is cached and renewed a few minutes early, so NetSuite sees one token
/// request an hour rather than one per call. There is no refresh token in this flow; when a token expires a new assertion is signed.
/// </summary>
public class NetSuiteAuth(IOptions<NetSuiteOptions> options, IHttpClientFactory http, TimeProvider clock)
{
    public const string ClientAssertionType = "urn:ietf:params:oauth:client-assertion-type:jwt-bearer";
    static readonly SemaphoreSlim Gate = new(1, 1);
    static string? _token;
    static DateTimeOffset _expires;
    static string? _forClient;

    /// <summary>Creates the client assertion. Public so it can be checked in tests without calling NetSuite.</summary>
    public static string CreateAssertion(NetSuiteOptions o, DateTimeOffset now, string? jti = null)
    {
        var (alg, signer) = SignerFor(o.PrivateKeyPem);
        var header = new Dictionary<string, object> { ["typ"] = "JWT", ["alg"] = alg, ["kid"] = o.CertificateId.Trim() };
        var iat = now.ToUnixTimeSeconds();
        var payload = new Dictionary<string, object>
        {
            ["iss"] = o.ClientId.Trim(),
            ["scope"] = string.Join(',', o.Scope.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)),
            ["aud"] = o.TokenUrl,
            ["iat"] = iat,
            // NetSuite requires exp to be less than 60 minutes after iat. Five minutes is plenty for one token request.
            ["exp"] = iat + 300,
            ["jti"] = jti ?? Guid.NewGuid().ToString("N"),
        };
        var head = B64(JsonSerializer.SerializeToUtf8Bytes(header));
        var body = B64(JsonSerializer.SerializeToUtf8Bytes(payload));
        var signingInput = Encoding.ASCII.GetBytes($"{head}.{body}");
        return $"{head}.{body}.{B64(signer(signingInput))}";
    }

    /// <summary>RSA keys sign PS256 (RSA-PSS, SHA-256, salt = hash length). EC keys sign ES256/ES384/ES512 by curve size.
    /// NetSuite does not accept RS256 for this flow.</summary>
    static (string Alg, Func<byte[], byte[]> Sign) SignerFor(string pem)
    {
        if (string.IsNullOrWhiteSpace(pem)) throw new NetSuiteException("The NetSuite private key is not set.", "NOT_CONFIGURED");
        pem = pem.Replace("\\n", "\n").Trim(); // Render stores multi-line values with literal \n when pasted on one line
        if (pem.Contains("EC PRIVATE KEY") || TryEc(pem) is not null)
        {
            var ec = ECDsa.Create();
            ec.ImportFromPem(pem);
            var size = ec.KeySize;
            var (alg, hash) = size switch
            {
                256 => ("ES256", HashAlgorithmName.SHA256),
                384 => ("ES384", HashAlgorithmName.SHA384),
                521 => ("ES512", HashAlgorithmName.SHA512),
                _ => throw new NetSuiteException($"NetSuite accepts EC keys of 256, 384 or 521 bits; this key is {size}.", "BAD_KEY"),
            };
            // JWS wants the raw r||s signature, which is what IeeeP1363 gives.
            return (alg, data => ec.SignData(data, hash, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        }
        var rsa = RSA.Create();
        try { rsa.ImportFromPem(pem); }
        catch (Exception e) when (e is ArgumentException or CryptographicException)
        { throw new NetSuiteException("The NetSuite private key couldn't be read. Paste the PEM private key that matches the mapped certificate.", "BAD_KEY"); }
        if (rsa.KeySize is not (3072 or 4096))
            throw new NetSuiteException($"NetSuite needs an RSA key of 3072 or 4096 bits; this key is {rsa.KeySize}.", "BAD_KEY");
        return ("PS256", data => rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pss));
    }

    static ECDsa? TryEc(string pem)
    {
        if (!pem.Contains("PRIVATE KEY")) return null;
        try { var ec = ECDsa.Create(); ec.ImportFromPem(pem); return ec; } catch { return null; }
    }

    static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public async Task<string> GetTokenAsync(CancellationToken ct, bool forceNew = false)
    {
        var o = options.Value;
        if (!o.Configured) throw new NetSuiteException("NetSuite is not connected. Set the NetSuite settings on the server first.", "NOT_CONFIGURED");
        var now = clock.GetUtcNow();
        if (!forceNew && _token is not null && _forClient == o.ClientId + o.AccountId && now < _expires) return _token;
        await Gate.WaitAsync(ct);
        try
        {
            now = clock.GetUtcNow();
            if (!forceNew && _token is not null && _forClient == o.ClientId + o.AccountId && now < _expires) return _token;
            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_assertion_type"] = ClientAssertionType,
                ["client_assertion"] = CreateAssertion(o, now),
            });
            using var res = await http.CreateClient("netsuite").PostAsync(o.TokenUrl, form, ct);
            var text = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode)
                throw new NetSuiteException(TokenError(text, (int)res.StatusCode), "TOKEN_REFUSED", (int)res.StatusCode);
            using var doc = JsonDocument.Parse(text);
            _token = doc.RootElement.GetProperty("access_token").GetString();
            var life = doc.RootElement.TryGetProperty("expires_in", out var ei) && ei.TryGetInt32(out var s) ? s : 3600;
            _expires = now.AddSeconds(Math.Max(60, life - 300)); // renew 5 minutes early
            _forClient = o.ClientId + o.AccountId;
            return _token!;
        }
        finally { Gate.Release(); }
    }

    /// <summary>Forgets the cached token (after a 401, or when settings change).</summary>
    public static void Reset() { _token = null; _expires = default; _forClient = null; }

    /// <summary>NetSuite answers token errors as OAuth errors (error, error_description). Explain the usual causes in plain words.</summary>
    static string TokenError(string body, int status)
    {
        string? code = null;
        try { using var d = JsonDocument.Parse(body); code = d.RootElement.TryGetProperty("error", out var e) ? e.GetString() : null; } catch { }
        return code switch
        {
            "invalid_client" => "NetSuite refused the connection (invalid_client). Check the Client ID, the Certificate ID and that the certificate is mapped to this integration, entity and role.",
            "invalid_grant" => "NetSuite refused the token request (invalid_grant). Check the server clock and that the certificate hasn't expired or been revoked.",
            "unauthorized_client" => "The integration record doesn't allow client credentials. Tick Client Credentials (Machine to Machine) Grant on it.",
            "invalid_scope" => "The integration record doesn't allow the requested scope. Tick REST Web Services on it.",
            _ => $"NetSuite refused the token request ({status}{(code is null ? "" : ", " + code)}).",
        };
    }
}

public class NetSuiteException(string message, string code, int status = 0) : Exception(message)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}
