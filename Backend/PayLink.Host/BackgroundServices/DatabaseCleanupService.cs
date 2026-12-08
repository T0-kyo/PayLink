using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Data;
using PayLink.Host.Configuration;
using PayLink.Host.Persistence;


namespace PayLink.Host.BackgroundServices;

public class DatabaseCleanupService : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly CleanupSettings _settings;
    private readonly ILogger<DatabaseCleanupService> _logger;

    public DatabaseCleanupService(
        IServiceProvider serviceProvider, 
        IOptions<CleanupSettings> settings,
        ILogger<DatabaseCleanupService> logger)
    {
        _serviceProvider = serviceProvider;
        _settings = settings.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromHours(_settings.IntervalHours), stoppingToken);

                using var scope = _serviceProvider.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

                var now = DateTime.UtcNow;

                var idempotencyCutoff = now.AddHours(-_settings.IdempotencyRetentionHours);
                var expiredKeys = await dbContext.Set<IdempotencyRecord>()
                    .Where(x => x.CreatedAt < idempotencyCutoff)
                    .ExecuteDeleteAsync(stoppingToken);

                var deadLetterCount = await dbContext.Set<OutboxMessage>()
                    .CountAsync(x => x.RetryCount >= 3, stoppingToken);

                if (deadLetterCount > 0)
                {
                    _logger.LogCritical($"ALERT: Found {deadLetterCount} dead outbox messages that require investigation. Check the OutboxMessages table where RetryCount >= 3.");
                }

                var outboxCutoff = now.AddDays(-_settings.OutboxRetentionDays);
                var oldOutboxMessages = await dbContext.Set<OutboxMessage>()
                    .Where(x => x.ProcessedOn != null && x.ProcessedOn < outboxCutoff && x.RetryCount < 3)
                    .ExecuteDeleteAsync(stoppingToken);

                if (expiredKeys > 0 || oldOutboxMessages > 0)
                {
                    _logger.LogInformation($"Cleanup complete. Deleted {expiredKeys} idempotency keys and {oldOutboxMessages} outbox messages.");
                }
            }
            catch (Exception ex)
            {
                if (stoppingToken.IsCancellationRequested || ex is TaskCanceledException)
                {
                    break;
                }

                _logger.LogError(ex, "Error occurred during database cleanup.");
            }
        }
    }
}