using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PayLink.Notifications.Application.Ports;

namespace PayLink.Notifications.Infrastructure.Workers;

/// <summary>
/// Logs which email adapter is live when the host starts, so nobody assumes real mail is going out
/// while the fake provider is still the registered one.
/// The sender is resolved from its own scope because IEmailSender is scoped.
/// </summary>
internal sealed class EmailProviderStartupCheck(IServiceScopeFactory scopeFactory, ILogger<EmailProviderStartupCheck> logger)
    : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();

        logger.LogInformation(
            "Email channel is using {EmailAdapter}. Set Email:Provider and Smtp__Host / Smtp__User / Smtp__Password to switch.",
            sender.GetType().Name);

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
