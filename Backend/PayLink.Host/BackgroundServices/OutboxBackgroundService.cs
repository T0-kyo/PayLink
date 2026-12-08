using System.Text.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Data;
using PayLink.Host.Configuration;
using PayLink.Host.Persistence;


namespace PayLink.Host.BackgroundServices;

public class OutboxBackgroundService : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly OutboxSettings _settings;
    private readonly ILogger<OutboxBackgroundService> _logger;

    public OutboxBackgroundService(
        IServiceProvider serviceProvider, 
        IOptions<OutboxSettings> settings,
        ILogger<OutboxBackgroundService> logger)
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
                await Task.Delay(TimeSpan.FromSeconds(_settings.PollingIntervalSeconds), stoppingToken);

                using var scope = _serviceProvider.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

                var messages = await dbContext.Set<OutboxMessage>()
                    .Where(x => x.ProcessedOn == null)
                    .OrderBy(x => x.OccurredOn)
                    .Take(_settings.BatchSize)
                    .ToListAsync(stoppingToken);

                if (!messages.Any()) continue;

                var tasks = messages.Select(async message =>
                {
                    using var innerScope = _serviceProvider.CreateScope();
                    var innerMediator = innerScope.ServiceProvider.GetRequiredService<IMediator>();

                    try
                    {
                        var eventType = Type.GetType(message.Type);
                        if (eventType == null)
                        {
                            _logger.LogWarning($"Unknown event type: {message.Type}");
                            message.ProcessedOn = DateTime.UtcNow;
                            return;
                        }

                        var integrationEvent = JsonSerializer.Deserialize(message.Content, eventType);
                        if (integrationEvent != null)
                        {
                            await innerMediator.Publish(integrationEvent, stoppingToken);
                        }

                        message.ProcessedOn = DateTime.UtcNow;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, $"Failed to process outbox message {message.Id}");

                        message.RetryCount++;
                        message.Error = ex.Message;

                        if (message.RetryCount >= 3)
                        {
                            _logger.LogCritical($"Message {message.Id} failed 3 times. Moving to Dead Letter status.");
                            message.ProcessedOn = DateTime.UtcNow;
                        }
                        else
                        {
                            message.ProcessedOn = null; 
                        }
                    }            
                });

                await Task.WhenAll(tasks);

                await dbContext.SaveChangesAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                if (stoppingToken.IsCancellationRequested || ex is TaskCanceledException)
                {
                    break;
                }

                _logger.LogError(ex, "Critical error in Outbox Background Service. Retrying in a few seconds...");
            }
        }
    }
}