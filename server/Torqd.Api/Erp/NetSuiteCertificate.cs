using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Torqd.Api.Erp;

/// <summary>
/// Builds a self-signed x.509 certificate NetSuite can take for OAuth 2.0 client credentials.
/// RSA keys are 3072 or 4096 bits and the certificate is signed RSA-PSS with SHA-256.
/// EC keys are P-256, P-384, or P-521. Validity is 730 days, inside the two-year maximum.
/// </summary>
public static class NetSuiteCertificate
{
    public static readonly string[] Kinds = ["rsa4096", "rsa3072", "p256", "p384", "p521"];

    public static (string PrivateKeyPem, string CertificatePem, DateTimeOffset NotAfter) Create(string kind)
    {
        var notBefore = DateTimeOffset.UtcNow.AddMinutes(-5);
        var notAfter = notBefore.AddDays(730);
        var subject = new X500DistinguishedName("CN=TORQD QMS");
        switch (kind)
        {
            case "rsa4096":
            case "rsa3072":
            {
                using var rsa = RSA.Create(kind == "rsa4096" ? 4096 : 3072);
                var req = new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
                using var cert = req.CreateSelfSigned(notBefore, notAfter);
                return (rsa.ExportPkcs8PrivateKeyPem(), cert.ExportCertificatePem(), notAfter);
            }
            case "p256":
            case "p384":
            case "p521":
            {
                var curve = kind switch
                {
                    "p256" => ECCurve.NamedCurves.nistP256,
                    "p384" => ECCurve.NamedCurves.nistP384,
                    _ => ECCurve.NamedCurves.nistP521,
                };
                var hash = kind switch
                {
                    "p256" => HashAlgorithmName.SHA256,
                    "p384" => HashAlgorithmName.SHA384,
                    _ => HashAlgorithmName.SHA512,
                };
                using var ec = ECDsa.Create(curve);
                var req = new CertificateRequest(subject, ec, hash);
                using var cert = req.CreateSelfSigned(notBefore, notAfter);
                return (ec.ExportPkcs8PrivateKeyPem(), cert.ExportCertificatePem(), notAfter);
            }
            default:
                throw new NetSuiteException("Choose RSA 4096, RSA 3072, P-256, P-384, or P-521.", "BAD_KEY");
        }
    }
}
