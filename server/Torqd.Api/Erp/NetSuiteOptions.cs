namespace Torqd.Api.Erp;

/// <summary>
/// NetSuite connection, read from configuration (Render environment variables). Every secret stays in the environment; nothing
/// here is stored in the database or shown on screen.
///
/// NetSuite requirements this follows (NetSuite Help: OAuth 2.0 Client Credentials Flow):
/// - OAuth 2.0 client credentials (machine to machine). Token-based authentication (TBA) is not used: NetSuite stops new TBA
///   integrations in 2027.1 and ends TBA support (tentatively) in 2028.2.
/// - The JWT client assertion is signed with the private key of a certificate mapped in NetSuite at
///   Setup &gt; Integration &gt; Manage Authentication &gt; OAuth 2.0 Client Credentials (M2M) Setup. Header: typ JWT, alg PS256
///   (or ES256/ES384/ES512 for an EC key), kid = the Certificate ID NetSuite shows. Payload: iss = the integration record's
///   client ID, scope, aud = the token endpoint, iat, exp (less than 60 minutes after iat).
/// - RSA keys must be 3072 or 4096 bits; EC keys 256, 384 or 521 bits; certificates last at most two years.
/// </summary>
public class NetSuiteOptions
{
    /// <summary>NetSuite account ID as shown in NetSuite (e.g. 1234567 or 1234567_SB1 for sandbox 1).</summary>
    public string AccountId { get; set; } = "";
    /// <summary>The Client ID (consumer key) from the integration record. The client secret is not used by M2M.</summary>
    public string ClientId { get; set; } = "";
    /// <summary>The Certificate ID NetSuite generated when the certificate was mapped. Sent as the JWT kid.</summary>
    public string CertificateId { get; set; } = "";
    /// <summary>The certificate's private key, PEM (PKCS#8 or PKCS#1 for RSA, SEC1 or PKCS#8 for EC). Kept only in the environment.</summary>
    public string PrivateKeyPem { get; set; } = "";
    /// <summary>Comma separated: rest_webservices, restlets, suite_analytics. REST web services is what this connector uses.</summary>
    public string Scope { get; set; } = "rest_webservices";
    /// <summary>Turns the scheduled sync on. Off by default; nothing is sent to NetSuite until an Admin turns it on.</summary>
    public bool SyncEnabled { get; set; }
    /// <summary>Minutes between scheduled pulls.</summary>
    public int SyncMinutes { get; set; } = 30;
    /// <summary>Lets TORQD send quality holds, MRB dispositions and chargebacks back to NetSuite. Off by default (read-only).</summary>
    public bool WriteBackEnabled { get; set; }
    /// <summary>NetSuite internal id of the account MRB scrap adjustments post to (write-back).</summary>
    public string ScrapAccountId { get; set; } = "";
    /// <summary>NetSuite internal id of the inventory location MRB adjustments come from (write-back).</summary>
    public string LocationId { get; set; } = "";
    /// <summary>OneWorld accounts: the subsidiary internal id for write-backs. Leave blank on a single-subsidiary account.</summary>
    public string SubsidiaryId { get; set; } = "";
    /// <summary>Optional: override the base host (tests point this at a fake server). Normally empty.</summary>
    public string BaseUrlOverride { get; set; } = "";

    public bool Configured => !string.IsNullOrWhiteSpace(AccountId) && !string.IsNullOrWhiteSpace(ClientId)
        && !string.IsNullOrWhiteSpace(CertificateId) && !string.IsNullOrWhiteSpace(PrivateKeyPem);

    /// <summary>NetSuite's host uses the account ID lower case with "_" turned into "-" (1234567_SB1 → 1234567-sb1).</summary>
    public string HostAccount => AccountId.Trim().ToLowerInvariant().Replace('_', '-');

    public string BaseUrl => string.IsNullOrWhiteSpace(BaseUrlOverride)
        ? $"https://{HostAccount}.suitetalk.api.netsuite.com"
        : BaseUrlOverride.TrimEnd('/');

    /// <summary>The token endpoint. Also the JWT aud claim.</summary>
    public string TokenUrl => $"{BaseUrl}/services/rest/auth/oauth2/v1/token";

    public bool IsSandbox => AccountId.Contains("_SB", StringComparison.OrdinalIgnoreCase);
}
