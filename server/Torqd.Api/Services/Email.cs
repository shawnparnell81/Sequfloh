using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Torqd.Api.Services;

/// <summary>
/// Outgoing mail through any SMTP server the company already has or a free tier (for example a Gmail app password).
/// Empty means no email: invites show a link to copy and scheduled reports are kept on the report.
/// </summary>
public class EmailOptions
{
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public bool UseSsl { get; set; } = true;
    public string UserName { get; set; } = "";
    public string Password { get; set; } = "";
    public string From { get; set; } = "";
    public string FromName { get; set; } = "TORQ'D";
    public bool Configured => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(From);
}

/// <summary>The address people open, used in invite and share links. Falls back to the address of the request.</summary>
public class AppOptions
{
    public string PublicUrl { get; set; } = "";
    public string BaseUrl(HttpRequest? request) =>
        !string.IsNullOrWhiteSpace(PublicUrl) ? PublicUrl.TrimEnd('/') : request is null ? "" : $"{request.Scheme}://{request.Host}";
}

public record EmailAttachment(string FileName, byte[] Content, string ContentType);

public interface IEmailSender
{
    bool Configured { get; }
    Task SendAsync(IReadOnlyList<string> to, string subject, string body, IReadOnlyList<EmailAttachment>? attachments, CancellationToken ct);
}

public class SmtpEmailSender(IOptions<EmailOptions> options) : IEmailSender
{
    public bool Configured => options.Value.Configured;

    public async Task SendAsync(IReadOnlyList<string> to, string subject, string body, IReadOnlyList<EmailAttachment>? attachments, CancellationToken ct)
    {
        var o = options.Value;
        if (!o.Configured) throw new InvalidOperationException("Email isn't set up.");
        using var msg = new MailMessage { From = new MailAddress(o.From, o.FromName), Subject = subject, Body = body, IsBodyHtml = false };
        foreach (var t in to) msg.To.Add(t);
        foreach (var a in attachments ?? []) msg.Attachments.Add(new Attachment(new MemoryStream(a.Content), a.FileName, a.ContentType));
        using var client = new SmtpClient(o.Host, o.Port) { EnableSsl = o.UseSsl, DeliveryMethod = SmtpDeliveryMethod.Network };
        if (!string.IsNullOrWhiteSpace(o.UserName)) client.Credentials = new NetworkCredential(o.UserName, o.Password);
        await client.SendMailAsync(msg, ct);
    }
}

/// <summary>Random link tokens. Only the SHA-256 of a token is stored, so a database copy can't be turned back into links.</summary>
public static class LinkTokens
{
    public static string New() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
}
