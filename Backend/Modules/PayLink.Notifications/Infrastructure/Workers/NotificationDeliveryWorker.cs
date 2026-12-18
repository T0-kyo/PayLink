using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Notifications.Application;

namespace PayLink.Notifications.Infrastructure.Workers;

internal sealed class NotificationDeliveryWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<NotificationSettings> options,
    ILogger<NotificationDeliveryWorker> logger) : BackgroundService
{
    private readonly NotificationSettings _settings = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            // Guardrail 7: top-level try/catch so a DB outage can never crash the host.
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(_settings.PollingIntervalSeconds), stoppingToken);

                using var scope = scopeFactory.CreateScope();
                var processor = scope.ServiceProvider.GetRequiredService<NotificationDeliveryProcessor>();

                var processed = await processor.ProcessDueAsync(stoppingToken);

                if (processed > 0)
                    logger.LogInformation("Notification delivery pass handled {Count} notification(s).", processed);
            }
            catch (Exception ex)
            {
                if (stoppingToken.IsCancellationRequested || ex is OperationCanceledException)
                    break;

                logger.LogError(ex, "Error in Notification delivery worker. Retrying on next poll...");
            }
        }
    }
}
