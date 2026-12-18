using Microsoft.Extensions.Logging;
using PayLink.Notifications.Application.Ports;

namespace PayLink.Notifications.Infrastructure.Adapters;

internal sealed class FakePushSender(IFakeProviderControl control, ILogger<FakePushSender> logger) : IPushSender
{
    public Task SendAsync(string deviceToken, string title, string body, CancellationToken ct = default)
    {
        if (control.PushShouldFail)
            throw new InvalidOperationException("Push provider unavailable (simulated).");

        logger.LogInformation("[FAKE PUSH] to {Token}: {Title} - {Body}", deviceToken, title, body);
        return Task.CompletedTask;
    }
}
