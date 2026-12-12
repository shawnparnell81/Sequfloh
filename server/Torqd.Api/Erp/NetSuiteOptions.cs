namespace Torqd.Api.Erp;

/// <summary>
/// One NetSuite connection, built from the saved profile. Secrets are filled in memory only for a call.
/// Nothing here is written to a log.
/// </summary>
public class NetSuiteOptions
{
    /// <summary>sandbox or production.</summary>
    public string Profile { get; set; } = "sandbox";
    public bool Enabled { get; set; }
    /// <summary>Account ID as shown in NetSuite, for example 1234567 or 1234567_SB1.</summary>
    public string AccountId { get; set; } = "";
    /// <summary>m2m or tba.</summary>
    public string AuthMethod { get; set; } = "m2m";
    /// <summary>Comma-separated scope for the JWT: restlets and/or rest_webservices, no spaces.</summary>
    public string Scope { get; set; } = "";
    public string ClientId { get; set; } = "";
    public string CertificateId { get; set; } = "";
    public string PrivateKeyPem { get; set; } = "";
    public string ConsumerKey { get; set; } = "";
    public string ConsumerSecret { get; set; } = "";
    public string TokenId { get; set; } = "";
    public string TokenSecret { get; set; } = "";
    public string RestletScriptId { get; set; } = "";
    public string RestletDeployId { get; set; } = "";
    /// <summary>From NetSuite__WriteBackEnabled. Off unless that Render setting is true.</summary>
    public bool WriteBackEnabled { get; set; }
    public string ScrapAccountId { get; set; } = "";
    public string LocationId { get; set; } = "";
    public string SubsidiaryId { get; set; } = "";
    public int SyncMinutes { get; set; } = 30;
    public bool IsSandbox => AccountId.Contains("_SB", StringComparison.OrdinalIgnoreCase)
        || AccountId.Contains("-SB", StringComparison.OrdinalIgnoreCase);

    public bool IsM2M => !string.Equals(AuthMethod, "tba", StringComparison.OrdinalIgnoreCase);

    public bool Configured => IsM2M
        ? !string.IsNullOrWhiteSpace(AccountId) && !string.IsNullOrWhiteSpace(ClientId)
            && !string.IsNullOrWhiteSpace(CertificateId) && !string.IsNullOrWhiteSpace(PrivateKeyPem)
            && !string.IsNullOrWhiteSpace(Scope)
        : !string.IsNullOrWhiteSpace(AccountId) && !string.IsNullOrWhiteSpace(ConsumerKey)
            && !string.IsNullOrWhiteSpace(ConsumerSecret) && !string.IsNullOrWhiteSpace(TokenId)
            && !string.IsNullOrWhiteSpace(TokenSecret);

    /// <summary>Account-specific host: underscore becomes a hyphen, letters become lowercase. 1234567_SB1 → 1234567-sb1.</summary>
    public static string HostFor(string accountId) => accountId.Trim().ToLowerInvariant().Replace('_', '-');

    /// <summary>TBA realm: the account ID, uppercase, hyphen written as underscore. 1234567-sb1 → 1234567_SB1.</summary>
    public static string RealmFor(string accountId) => accountId.Trim().ToUpperInvariant().Replace('-', '_');

    public string HostAccount => HostFor(AccountId);
    public string Realm => RealmFor(AccountId);

    public string BaseUrl => $"https://{HostAccount}.suitetalk.api.netsuite.com";
    public string TokenUrl => $"{BaseUrl}/services/rest/auth/oauth2/v1/token";
    public string RestletHost => $"https://{HostAccount}.restlets.api.netsuite.com";

    public string? RestletUrl =>
        string.IsNullOrWhiteSpace(AccountId) || string.IsNullOrWhiteSpace(RestletScriptId) || string.IsNullOrWhiteSpace(RestletDeployId)
            ? null
            : $"{RestletHost}/app/site/hosting/restlet.nl?script={Uri.EscapeDataString(RestletScriptId.Trim())}&deploy={Uri.EscapeDataString(RestletDeployId.Trim())}";

    public bool WriteBackReady => !string.IsNullOrWhiteSpace(ScrapAccountId) && !string.IsNullOrWhiteSpace(LocationId);

    public string MissingMessage()
    {
        if (string.IsNullOrWhiteSpace(AccountId)) return "Enter the account ID first.";
        if (IsM2M)
        {
            var missing = new List<string>();
            if (string.IsNullOrWhiteSpace(ClientId)) missing.Add("client ID");
            if (string.IsNullOrWhiteSpace(CertificateId)) missing.Add("certificate ID");
            if (string.IsNullOrWhiteSpace(PrivateKeyPem)) missing.Add("private key");
            if (string.IsNullOrWhiteSpace(Scope)) missing.Add("at least one scope (REST Web Services or RESTlets)");
            return missing.Count == 0 ? "" : "Fill in the " + string.Join(", ", missing) + ", then test again.";
        }
        var tba = new List<string>();
        if (string.IsNullOrWhiteSpace(ConsumerKey)) tba.Add("consumer key");
        if (string.IsNullOrWhiteSpace(ConsumerSecret)) tba.Add("consumer secret");
        if (string.IsNullOrWhiteSpace(TokenId)) tba.Add("token ID");
        if (string.IsNullOrWhiteSpace(TokenSecret)) tba.Add("token secret");
        return tba.Count == 0 ? "" : "Fill in the " + string.Join(", ", tba) + ", then test again.";
    }
}

/// <summary>Render environment fallback (NetSuite__*). Used only when the saved profile has no credentials of its own.</summary>
public class NetSuiteEnvSettings
{
    public string AccountId { get; set; } = "";
    public string ClientId { get; set; } = "";
    public string CertificateId { get; set; } = "";
    public string PrivateKeyPem { get; set; } = "";
    public string Scope { get; set; } = "rest_webservices";
    public int SyncMinutes { get; set; } = 30;
    public bool WriteBackEnabled { get; set; }
    public string ScrapAccountId { get; set; } = "";
    public string LocationId { get; set; } = "";
    public string SubsidiaryId { get; set; } = "";

    public bool Configured => !string.IsNullOrWhiteSpace(AccountId) && !string.IsNullOrWhiteSpace(ClientId)
        && !string.IsNullOrWhiteSpace(CertificateId) && !string.IsNullOrWhiteSpace(PrivateKeyPem);
}
