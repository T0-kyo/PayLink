using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using PayLink.Notifications.Application.Ports;

namespace PayLink.Notifications.Infrastructure.Adapters;

/// <summary>
/// Real email adapter: plain SMTP submission, so any provider works through configuration alone.
/// The only knobs are the ones in <see cref="SmtpSettings"/>; there is no per-provider code path.
///
/// Every failure throws, exactly like the fake providers do, so the delivery worker records it through
/// Notification.RegisterFailure and the existing retry / Undelivered rules keep working unchanged.
/// The caller's cancellation token (the configured send timeout) is passed to every SMTP call, so a
/// hanging connection is a failed attempt, not a stuck worker.
/// </summary>
internal sealed class SmtpEmailSender(IOptions<SmtpSettings> options, ILogger<SmtpEmailSender> logger)
    : IEmailSender
{
    private readonly SmtpSettings _settings = options.Value;

    public async Task SendAsync(string emailAddress, string subject, string body, CancellationToken ct = default)
    {
        if (_settings.Host is not { Length: > 0 } host ||
            _settings.User is not { Length: > 0 } user ||
            _settings.Password is not { Length: > 0 } password)
        {
            throw new InvalidOperationException(
                "SMTP is not configured. Set Smtp__Host, Smtp__User and Smtp__Password in .env.");
        }

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_settings.FromName, _settings.SenderAddress));
        message.To.Add(MailboxAddress.Parse(emailAddress));
        message.Subject = subject;
        message.Body = new TextPart("plain") { Text = body };

        using var client = new SmtpClient();

        await client.ConnectAsync(
            host,
            _settings.Port,
            _settings.UseStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.SslOnConnect,
            ct);

        await client.AuthenticateAsync(user, password, ct);
        await client.SendAsync(FormatOptions.Default, new SmtpSendRequest(message), ct);
        await client.DisconnectAsync(quit: true, ct);

        logger.LogInformation("[SMTP] sent '{Subject}' to {Email} via {Host}:{Port}",
            subject, emailAddress, host, _settings.Port);
    }
}
