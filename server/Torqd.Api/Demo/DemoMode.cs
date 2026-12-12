using Npgsql;

namespace Torqd.Api.Demo;

/// <summary>Demo copy of the app. On only when DEMO_MODE is true. Production leaves it unset.</summary>
public static class DemoMode
{
    public const string SeededKey = "demo.seeded";

    public static bool On(IConfiguration? config = null)
    {
        var v = config?["DEMO_MODE"];
        if (string.IsNullOrWhiteSpace(v)) v = Environment.GetEnvironmentVariable("DEMO_MODE");
        return v is "1" or "true" or "TRUE" or "True";
    }

    public static string? Read(IConfiguration config, string key)
    {
        var v = config[key];
        if (string.IsNullOrWhiteSpace(v)) v = Environment.GetEnvironmentVariable(key);
        return string.IsNullOrWhiteSpace(v) ? null : v.Trim();
    }

    /// <summary>
    /// A free Render database sets DATABASE_URL. The app reads ConnectionStrings__Default.
    /// Used only in demo mode, and only when that connection string was not set.
    /// </summary>
    public static void ApplyConnectionFallback(ConfigurationManager config)
    {
        if (!On(config) || !string.IsNullOrWhiteSpace(config.GetConnectionString("Default"))) return;
        var url = Environment.GetEnvironmentVariable("DATABASE_URL");
        if (string.IsNullOrWhiteSpace(url)) return;
        config["ConnectionStrings:Default"] = ToNpgsql(url);
    }

    public static string ToNpgsql(string url)
    {
        if (!url.Contains("://", StringComparison.Ordinal)) return url;
        var uri = new Uri(url);
        var info = uri.UserInfo;
        var colon = info.IndexOf(':');
        var user = Uri.UnescapeDataString(colon < 0 ? info : info[..colon]);
        var pass = colon < 0 ? "" : Uri.UnescapeDataString(info[(colon + 1)..]);
        var ssl = SslMode.Require;
        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var i = pair.IndexOf('=');
            var k = Uri.UnescapeDataString(i < 0 ? pair : pair[..i]);
            var v = i < 0 ? "" : Uri.UnescapeDataString(pair[(i + 1)..]);
            if (!k.Equals("sslmode", StringComparison.OrdinalIgnoreCase)) continue;
            ssl = v.ToLowerInvariant() switch
            {
                "disable" => SslMode.Disable,
                "allow" => SslMode.Allow,
                "prefer" => SslMode.Prefer,
                "verify-ca" => SslMode.VerifyCA,
                "verify-full" => SslMode.VerifyFull,
                _ => SslMode.Require,
            };
        }
        return new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.IsDefaultPort ? 5432 : uri.Port,
            Username = user,
            Password = pass,
            Database = uri.AbsolutePath.Trim('/'),
            SslMode = ssl,
        }.ConnectionString;
    }
}
