using Microsoft.Extensions.Logging;
using PayLink.Notifications.Application.Ports;

namespace PayLink.Notifications.Infrastructure.Adapters;

internal sealed class FakeEmailSender(IFakeProviderControl control, ILogger<FakeEmailSender> logger) : IEmailSender
{
    public Task SendAsync(string emailAddress, string subject, string body, CancellationToken ct = default)
    {
        if (control.EmailShouldFail)
            throw new InvalidOperationException("Email provider unavailable (simulated).");

        logger.LogInformation("[FAKE EMAIL] to {Email}: {Subject} - {Body}", emailAddress, subject, body);
        return Task.CompletedTask;
    }
}
