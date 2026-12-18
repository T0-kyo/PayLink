using Microsoft.Extensions.Logging;
using PayLink.Notifications.Application.Ports;

namespace PayLink.Notifications.Infrastructure.Adapters;

internal sealed class FakeSmsSender(IFakeProviderControl control, ILogger<FakeSmsSender> logger) : ISmsSender
{
    public Task SendAsync(string phoneNumber, string message, CancellationToken ct = default)
    {
        if (control.SmsShouldFail)
            throw new InvalidOperationException("SMS provider unavailable (simulated).");

        logger.LogInformation("[FAKE SMS] to {Phone}: {Message}", phoneNumber, message);
        return Task.CompletedTask;
    }
}
