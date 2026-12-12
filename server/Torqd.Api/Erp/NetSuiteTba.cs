using System.Security.Cryptography;
using System.Text;

namespace Torqd.Api.Erp;

/// <summary>
/// Token-based authentication (OAuth 1.0a) for REST web services and RESTlets.
/// HMAC-SHA256. The realm is the account ID. Query parameters are part of the signature base string.
/// The realm is not part of the REST or RESTlet base string.
/// </summary>
public static class NetSuiteTba
{
    public const string SignatureMethod = "HMAC-SHA256";
    const string Alphabet = "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";

    /// <summary>20 characters, the length NetSuite shows for oauth_nonce.</summary>
    /// <summary>20 characters from a cryptographic generator. Bytes that would bias the alphabet are discarded.</summary>
    public static string NewNonce()
    {
        Span<char> chars = stackalloc char[20];
        Span<byte> buf = stackalloc byte[1];
        var i = 0;
        while (i < chars.Length)
        {
            RandomNumberGenerator.Fill(buf);
            if (buf[0] >= 248) continue; // 248 is a multiple of 62, so the remainder is uniform
            chars[i++] = Alphabet[buf[0] % Alphabet.Length];
        }
        return new string(chars);
    }

    /// <summary>RFC 5849 percent-encoding (the same set PHP rawurlencode leaves unencoded).</summary>
    public static string PercentEncode(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        var sb = new StringBuilder(bytes.Length * 3);
        foreach (var b in bytes)
        {
            if (b is (>= (byte)'A' and <= (byte)'Z') or (>= (byte)'a' and <= (byte)'z') or (>= (byte)'0' and <= (byte)'9')
                or (byte)'-' or (byte)'.' or (byte)'_' or (byte)'~')
                sb.Append((char)b);
            else
                sb.Append('%').Append(b.ToString("X2"));
        }
        return sb.ToString();
    }

    /// <summary>METHOD&amp;url-without-query&amp;sorted-parameters, each piece percent-encoded. Scheme and host are lowercase.</summary>
    public static string BaseString(string method, string url, IReadOnlyDictionary<string, string> oauth)
    {
        var (baseUrl, query) = Split(url);
        var pairs = new List<(string Name, string Value)>();
        foreach (var kv in oauth)
            pairs.Add((Decode(kv.Key), Decode(kv.Value)));
        if (query.Length > 0)
        {
            foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var eq = part.IndexOf('=');
                var name = eq < 0 ? part : part[..eq];
                var value = eq < 0 ? "" : part[(eq + 1)..];
                pairs.Add((Decode(name), Decode(value)));
            }
        }
        pairs.Sort((a, b) =>
        {
            var c = string.CompareOrdinal(a.Name, b.Name);
            return c != 0 ? c : string.CompareOrdinal(a.Value, b.Value);
        });
        var param = string.Join("&", pairs.Select(p => PercentEncode(p.Name) + "=" + PercentEncode(p.Value)));
        return string.Join("&", PercentEncode(method.ToUpperInvariant()), PercentEncode(baseUrl), PercentEncode(param));
    }

    public static string Sign(string baseString, string consumerSecret, string tokenSecret)
    {
        var key = PercentEncode(consumerSecret) + "&" + PercentEncode(tokenSecret);
        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(baseString));
        return Convert.ToBase64String(mac);
    }

    /// <summary>The Authorization header value, OAuth parameters already percent-encoded, signature included.</summary>
    public static string AuthorizationHeader(string method, string url, string realm, string consumerKey, string consumerSecret, string tokenId, string tokenSecret, string nonce, string timestamp)
    {
        var oauth = new Dictionary<string, string>
        {
            ["oauth_consumer_key"] = consumerKey,
            ["oauth_token"] = tokenId,
            ["oauth_nonce"] = nonce,
            ["oauth_timestamp"] = timestamp,
            ["oauth_signature_method"] = SignatureMethod,
            ["oauth_version"] = "1.0",
        };
        var signature = Sign(BaseString(method, url, oauth), consumerSecret, tokenSecret);
        var restlet = url.Contains("://", StringComparison.Ordinal) && new Uri(url).Host.Contains("restlets.api.netsuite.com", StringComparison.OrdinalIgnoreCase);
        // REST web services and RESTlets use a different parameter order in NetSuite's header examples. The signature does not depend on that order.
        var names = restlet
            ? new[] { "oauth_consumer_key", "oauth_token", "oauth_nonce", "oauth_timestamp", "oauth_signature_method", "oauth_version" }
            : new[] { "oauth_token", "oauth_consumer_key", "oauth_nonce", "oauth_timestamp", "oauth_signature_method", "oauth_version" };
        var parts = new List<string> { "realm=\"" + PercentEncode(realm) + "\"" };
        foreach (var name in names) parts.Add(name + "=\"" + PercentEncode(oauth[name]) + "\"");
        parts.Add("oauth_signature=\"" + PercentEncode(signature) + "\"");
        return "OAuth " + string.Join(", ", parts);
    }

    static string Decode(string value) => Uri.UnescapeDataString(value.Replace("+", " "));

    static (string BaseUrl, string Query) Split(string url)
    {
        var q = url.IndexOf('?');
        var without = q < 0 ? url : url[..q];
        var query = q < 0 ? "" : url[(q + 1)..];
        var uri = new Uri(without);
        var port = uri.IsDefaultPort ? "" : ":" + uri.Port;
        var baseUrl = uri.Scheme.ToLowerInvariant() + "://" + uri.Host.ToLowerInvariant() + port + uri.AbsolutePath;
        return (baseUrl, query);
    }
}
