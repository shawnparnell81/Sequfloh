using Torqd.Api.Services;

namespace Torqd.Api.Demo;

/// <summary>Demo mode never sends mail, even when Email__Host is set.</summary>
public sealed class DemoEmailSender : IEmailSender
{
    public bool Configured => false;

    public Task SendAsync(IReadOnlyList<string> to, string subject, string body, IReadOnlyList<EmailAttachment>? attachments, CancellationToken ct) =>
        Task.CompletedTask;
}
