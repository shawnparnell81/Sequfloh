using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Torqd.Api.Files;

/// <summary>HS256 tokens, as the document server expects them.</summary>
public static class Jwt
{
    private static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] UnB64(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }

    public static string Sign(object payload, string secret)
    {
        var head = B64(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        var body = B64(JsonSerializer.SerializeToUtf8Bytes(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        var sig = B64(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{head}.{body}")));
        return $"{head}.{body}.{sig}";
    }

    /// <summary>Returns the payload when the signature is right, the algorithm is HS256 and it hasn't expired; otherwise null.</summary>
    public static JsonElement? Verify(string? token, string secret)
    {
        if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(secret)) return null;
        var parts = token.Split('.');
        if (parts.Length != 3) return null;
        try
        {
            using var head = JsonDocument.Parse(UnB64(parts[0]));
            if (!head.RootElement.TryGetProperty("alg", out var alg) || alg.GetString() != "HS256") return null;
            var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{parts[0]}.{parts[1]}"));
            if (!CryptographicOperations.FixedTimeEquals(expected, UnB64(parts[2]))) return null;
            var payload = JsonDocument.Parse(UnB64(parts[1])).RootElement.Clone();
            if (payload.TryGetProperty("exp", out var exp) && exp.TryGetInt64(out var e) && DateTimeOffset.UtcNow.ToUnixTimeSeconds() > e) return null;
            return payload;
        }
        catch
        {
            return null;
        }
    }
}
