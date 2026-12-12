using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Torqd.Api.Data;

namespace Torqd.Api.Erp;

/// <summary>One saved connection. sandbox or production. Secrets are the protected blob only.</summary>
public class NetSuiteProfile
{
    public string Profile { get; set; } = "";
    public bool IsActive { get; set; }
    public bool Enabled { get; set; }
    public string AccountId { get; set; } = "";
    /// <summary>m2m or tba.</summary>
    public string AuthMethod { get; set; } = "m2m";
    public bool ScopeRestWebServices { get; set; } = true;
    public bool ScopeRestlets { get; set; }
    public string RestletScriptId { get; set; } = "";
    public string RestletDeployId { get; set; } = "";
    /// <summary>Public certificate PEM, when TORQ'D generated one or a certificate was pasted with the key.</summary>
    public string CertificatePem { get; set; } = "";
    public DateTime? CertificateNotAfter { get; set; }
    /// <summary>Encrypted JSON of the secrets. Never logged and never returned to the browser.</summary>
    public string Secrets { get; set; } = "";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string UpdatedByName { get; set; } = "";
}

public class NetSuiteSecretBag
{
    public string ClientId { get; set; } = "";
    public string CertificateId { get; set; } = "";
    public string PrivateKeyPem { get; set; } = "";
    public string ConsumerKey { get; set; } = "";
    public string ConsumerSecret { get; set; } = "";
    public string TokenId { get; set; } = "";
    public string TokenSecret { get; set; } = "";
}

public record NetSuiteProfileInput(
    string Profile, bool Enabled, string AccountId, string AuthMethod, bool ScopeRestWebServices, bool ScopeRestlets,
    string? RestletScriptId, string? RestletDeployId, string? ClientId, string? CertificateId, string? PrivateKeyPem,
    string? ConsumerKey, string? ConsumerSecret, string? TokenId, string? TokenSecret);

/// <summary>Reads and writes the two connection profiles. Secret fields are encrypted with the data-protection keys already kept in the database.</summary>
public class NetSuiteSettingsStore(TorqdDb db, IDataProtectionProvider protection, IOptions<NetSuiteEnvSettings> env)
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    const string Purpose = "Torqd.NetSuite.Secrets.v1";
    IDataProtector Protector => protection.CreateProtector(Purpose);

    public async Task<string?> ActiveProfileAsync(CancellationToken ct = default)
    {
        var active = await db.NetSuiteProfiles.AsNoTracking().Where(p => p.IsActive).Select(p => p.Profile).FirstOrDefaultAsync(ct);
        return active is "production" or "sandbox" ? active : null;
    }

    /// <summary>The profile to call, if one is named. Credentials come from that saved profile, or from NetSuite__* when the profile has none. Enabled is only the tick box.</summary>
    public async Task<NetSuiteOptions> ResolveAsync(string? profile, CancellationToken ct = default)
    {
        if (profile is not ("sandbox" or "production")) profile = await ActiveProfileAsync(ct);
        var row = profile is null ? null : await db.NetSuiteProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.Profile == profile, ct);
        var saved = row is null ? null : ToOptions(row, Unprotect(row.Secrets));
        var o = saved is { Configured: true } ? saved : FromEnv(env.Value, profile ?? "sandbox");
        if (saved is { Configured: false })
        {
            o.Profile = saved.Profile;
            if (!env.Value.Configured) o = saved;
        }
        o.Enabled = row?.Enabled ?? false;
        ApplyEnvWriteBack(o, env.Value);
        return o;
    }

    public async Task<NetSuiteOptions?> LoadAsync(string? profile, CancellationToken ct = default)
    {
        profile = profile is "production" or "sandbox" ? profile : await ActiveProfileAsync(ct);
        var row = await db.NetSuiteProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.Profile == profile, ct);
        return row is null ? null : ToOptions(row, Unprotect(row.Secrets));
    }

    public async Task<object> PublicAsync(CancellationToken ct = default)
    {
        var rows = await db.NetSuiteProfiles.AsNoTracking().ToListAsync(ct);
        var active = rows.FirstOrDefault(r => r.IsActive)?.Profile;
        NetSuiteProfile? Row(string name) => rows.FirstOrDefault(r => r.Profile == name);
        return new { active, profiles = new[] { Public(Row("sandbox"), "sandbox"), Public(Row("production"), "production") } };
    }

    public async Task SetActiveAsync(string profile, CancellationToken ct)
    {
        if (profile is not ("sandbox" or "production")) throw new NetSuiteException("Choose the sandbox or the production connection.", "BAD_PROFILE");
        var rows = await db.NetSuiteProfiles.ToListAsync(ct);
        if (rows.All(r => r.Profile != profile))
            db.NetSuiteProfiles.Add(new NetSuiteProfile { Profile = profile, IsActive = true, ScopeRestWebServices = true });
        foreach (var r in rows) r.IsActive = r.Profile == profile;
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveAsync(NetSuiteProfileInput input, string who, CancellationToken ct)
    {
        if (input.Profile is not ("sandbox" or "production")) throw new NetSuiteException("Choose the sandbox or the production connection.", "BAD_PROFILE");
        var auth = input.AuthMethod == "tba" ? "tba" : "m2m";
        var account = (input.AccountId ?? "").Trim();
        if (account.Length > 0 && !AccountOk(account)) throw new NetSuiteException("The account ID can only use letters, digits, an underscore, or a hyphen.", "BAD_ACCOUNT");
        var row = await db.NetSuiteProfiles.FirstOrDefaultAsync(p => p.Profile == input.Profile, ct);
        if (row is null)
        {
            row = new NetSuiteProfile { Profile = input.Profile };
            db.NetSuiteProfiles.Add(row);
        }
        var bag = Unprotect(row.Secrets);
        bag.ClientId = Keep(input.ClientId, bag.ClientId);
        bag.CertificateId = Keep(input.CertificateId, bag.CertificateId);
        var pasted = NormalizeKey(input.PrivateKeyPem);
        if (pasted.Length > 0)
        {
            var newKey = PrivateKeyBlock(pasted) ?? pasted;
            try { _ = NetSuiteAuth.CreateAssertion(new NetSuiteOptions { AccountId = "1", ClientId = "c", CertificateId = "k", PrivateKeyPem = newKey, Scope = "rest_webservices" }, DateTimeOffset.UnixEpoch); }
            catch (NetSuiteException e) when (e.Code == "BAD_KEY") { throw; }
            if (!KeyMatches(row.CertificatePem, newKey)) { row.CertificatePem = ""; row.CertificateNotAfter = null; }
            ApplyEmbeddedCert(pasted, row);
            bag.PrivateKeyPem = newKey;
        }
        bag.ConsumerKey = Keep(input.ConsumerKey, bag.ConsumerKey);
        bag.ConsumerSecret = Keep(input.ConsumerSecret, bag.ConsumerSecret);
        bag.TokenId = Keep(input.TokenId, bag.TokenId);
        bag.TokenSecret = Keep(input.TokenSecret, bag.TokenSecret);
        row.Enabled = input.Enabled;
        row.AccountId = account;
        row.AuthMethod = auth;
        row.ScopeRestWebServices = input.ScopeRestWebServices;
        row.ScopeRestlets = input.ScopeRestlets;
        row.RestletScriptId = Digits(input.RestletScriptId);
        row.RestletDeployId = Digits(input.RestletDeployId);
        row.Secrets = Protect(bag);
        row.UpdatedAt = DateTime.UtcNow;
        row.UpdatedByName = who;
        await db.SaveChangesAsync(ct);
    }

    public async Task<(string Pem, DateTimeOffset NotAfter, bool CertificateIdCleared)> GenerateAsync(string profile, string kind, string who, CancellationToken ct)
    {
        if (profile is not ("sandbox" or "production")) throw new NetSuiteException("Choose the sandbox or the production connection.", "BAD_PROFILE");
        if (!NetSuiteCertificate.Kinds.Contains(kind)) throw new NetSuiteException("Choose RSA 4096, RSA 3072, P-256, P-384, or P-521.", "BAD_KEY");
        var (key, pem, notAfter) = NetSuiteCertificate.Create(kind);
        var row = await db.NetSuiteProfiles.FirstOrDefaultAsync(p => p.Profile == profile, ct);
        if (row is null)
        {
            row = new NetSuiteProfile { Profile = profile, ScopeRestWebServices = true };
            db.NetSuiteProfiles.Add(row);
        }
        var bag = Unprotect(row.Secrets);
        var clearedId = !string.IsNullOrWhiteSpace(bag.CertificateId);
        bag.PrivateKeyPem = key;
        // The new key does not match the Certificate ID already stored. Leave that id blank until the new certificate is mapped in NetSuite.
        if (clearedId) bag.CertificateId = "";
        row.Secrets = Protect(bag);
        row.CertificatePem = pem;
        row.CertificateNotAfter = notAfter.UtcDateTime;
        row.AuthMethod = string.IsNullOrWhiteSpace(row.AuthMethod) ? "m2m" : row.AuthMethod;
        row.UpdatedAt = DateTime.UtcNow;
        row.UpdatedByName = who;
        if (!await db.NetSuiteProfiles.AnyAsync(p => p.IsActive, ct)) row.IsActive = true;
        await db.SaveChangesAsync(ct);
        return (pem, notAfter, clearedId);
    }

    public async Task<string?> CertificatePemAsync(string profile, CancellationToken ct)
    {
        var pem = await db.NetSuiteProfiles.AsNoTracking().Where(p => p.Profile == profile).Select(p => p.CertificatePem).FirstOrDefaultAsync(ct);
        return string.IsNullOrWhiteSpace(pem) ? null : pem;
    }

    static NetSuiteOptions FromEnv(NetSuiteEnvSettings env, string profile) => new()
    {
        Profile = profile, AccountId = env.AccountId.Trim(), AuthMethod = "m2m",
        Scope = string.IsNullOrWhiteSpace(env.Scope) ? "rest_webservices" : env.Scope,
        ClientId = env.ClientId.Trim(), CertificateId = env.CertificateId.Trim(), PrivateKeyPem = env.PrivateKeyPem,
    };

    static void ApplyEnvWriteBack(NetSuiteOptions o, NetSuiteEnvSettings env)
    {
        o.WriteBackEnabled = env.WriteBackEnabled;
        o.ScrapAccountId = env.ScrapAccountId?.Trim() ?? "";
        o.LocationId = env.LocationId?.Trim() ?? "";
        o.SubsidiaryId = env.SubsidiaryId?.Trim() ?? "";
        o.SyncMinutes = env.SyncMinutes <= 0 ? 30 : env.SyncMinutes;
    }

    static NetSuiteOptions ToOptions(NetSuiteProfile row, NetSuiteSecretBag bag)
    {
        var scopes = new List<string>();
        if (row.ScopeRestlets) scopes.Add("restlets");
        if (row.ScopeRestWebServices) scopes.Add("rest_webservices");
        return new NetSuiteOptions
        {
            Profile = row.Profile, Enabled = row.Enabled, AccountId = row.AccountId, AuthMethod = row.AuthMethod,
            Scope = string.Join(',', scopes), ClientId = bag.ClientId, CertificateId = bag.CertificateId, PrivateKeyPem = bag.PrivateKeyPem,
            ConsumerKey = bag.ConsumerKey, ConsumerSecret = bag.ConsumerSecret, TokenId = bag.TokenId, TokenSecret = bag.TokenSecret,
            RestletScriptId = row.RestletScriptId, RestletDeployId = row.RestletDeployId,
        };
    }

    object Public(NetSuiteProfile? row, string name)
    {
        var bag = row is null ? new NetSuiteSecretBag() : Unprotect(row.Secrets);
        var o = row is null
            ? new NetSuiteOptions { Profile = name, Scope = "rest_webservices" }
            : ToOptions(row, bag);
        return new
        {
            profile = name,
            enabled = row?.Enabled ?? false,
            accountId = row?.AccountId ?? "",
            authMethod = row?.AuthMethod ?? "m2m",
            scopeRestWebServices = row?.ScopeRestWebServices ?? true,
            scopeRestlets = row?.ScopeRestlets ?? false,
            restletScriptId = row?.RestletScriptId ?? "",
            restletDeployId = row?.RestletDeployId ?? "",
            clientIdMask = Mask(bag.ClientId),
            certificateIdMask = Mask(bag.CertificateId),
            hasPrivateKey = bag.PrivateKeyPem.Length > 0,
            consumerKeyMask = Mask(bag.ConsumerKey),
            hasConsumerSecret = bag.ConsumerSecret.Length > 0,
            tokenIdMask = Mask(bag.TokenId),
            hasTokenSecret = bag.TokenSecret.Length > 0,
            hasCertificate = !string.IsNullOrWhiteSpace(row?.CertificatePem),
            certificateNotAfter = row?.CertificateNotAfter,
            configured = o.Configured,
            suiteTalkHost = string.IsNullOrWhiteSpace(o.AccountId) ? null : o.BaseUrl,
            restletUrl = o.RestletUrl,
        };
    }

    /// <summary>Last four characters only, and only for ids. Private keys and token secrets are not masked this way; callers only learn that they are set.</summary>
    public static string? Mask(string value) =>
        string.IsNullOrEmpty(value) ? null : value.Length <= 4 ? "••••" : "••••" + value[^4..];

    static string Keep(string? incoming, string previous) => string.IsNullOrWhiteSpace(incoming) ? previous : incoming.Trim();

    static string NormalizeKey(string? pem)
    {
        if (string.IsNullOrWhiteSpace(pem)) return "";
        return pem.Replace("\\n", "\n").Trim();
    }

    static bool AccountOk(string account)
    {
        if (account.Length > 40) return false;
        foreach (var c in account)
            if (!(char.IsAsciiLetterOrDigit(c) || c is '_' or '-')) return false;
        return true;
    }

    static string Digits(string? value)
    {
        var v = (value ?? "").Trim();
        if (v.Length > 20) throw new NetSuiteException("The RESTlet script and deploy ids are the numbers from the RESTlet URL.", "BAD_RESTLET");
        foreach (var c in v)
            if (!char.IsAsciiDigit(c)) throw new NetSuiteException("The RESTlet script and deploy ids are numbers.", "BAD_RESTLET");
        return v;
    }

    static bool KeyMatches(string certificatePem, string privateKeyPem)
    {
        if (string.IsNullOrWhiteSpace(certificatePem)) return true;
        try { using var _ = X509Certificate2.CreateFromPem(certificatePem, privateKeyPem); return true; }
        catch (Exception e) when (e is CryptographicException or ArgumentException) { return false; }
    }

    static void ApplyEmbeddedCert(string pem, NetSuiteProfile row)
    {
        var blocks = CertificateBlocks(pem).ToList();
        if (blocks.Count == 0) return;
        var key = PrivateKeyBlock(pem) ?? pem;
        foreach (var block in blocks)
        {
            try
            {
                using var cert = X509Certificate2.CreateFromPem(block, key);
                row.CertificatePem = cert.ExportCertificatePem();
                row.CertificateNotAfter = cert.NotAfter.ToUniversalTime();
                return;
            }
            catch (Exception e) when (e is CryptographicException or ArgumentException) { /* this certificate is not the one for the private key */ }
        }
        throw new NetSuiteException("The certificate in that file does not match the private key.", "BAD_KEY");
    }

    static string? PrivateKeyBlock(string pem)
    {
        foreach (var start in new[] { "-----BEGIN PRIVATE KEY-----", "-----BEGIN EC PRIVATE KEY-----", "-----BEGIN RSA PRIVATE KEY-----" })
        {
            var a = pem.IndexOf(start, StringComparison.Ordinal);
            if (a < 0) continue;
            var end = "-----END" + start["-----BEGIN".Length..];
            var b = pem.IndexOf(end, a, StringComparison.Ordinal);
            if (b < 0) continue;
            return pem[a..(b + end.Length)];
        }
        return null;
    }

    static IEnumerable<string> CertificateBlocks(string pem)
    {
        const string start = "-----BEGIN CERTIFICATE-----";
        const string end = "-----END CERTIFICATE-----";
        var i = 0;
        while (true)
        {
            var a = pem.IndexOf(start, i, StringComparison.Ordinal);
            if (a < 0) yield break;
            var b = pem.IndexOf(end, a, StringComparison.Ordinal);
            if (b < 0) yield break;
            b += end.Length;
            yield return pem[a..b];
            i = b;
        }
    }

    string Protect(NetSuiteSecretBag bag) => Protector.Protect(JsonSerializer.Serialize(bag, Json));

    NetSuiteSecretBag Unprotect(string stored)
    {
        if (string.IsNullOrWhiteSpace(stored)) return new NetSuiteSecretBag();
        try { return JsonSerializer.Deserialize<NetSuiteSecretBag>(Protector.Unprotect(stored), Json) ?? new NetSuiteSecretBag(); }
        catch (Exception e) when (e is CryptographicException or JsonException or FormatException)
        { throw new NetSuiteException("The saved NetSuite secret could not be read. Enter it again.", "SECRET_UNREADABLE"); }
    }
}
