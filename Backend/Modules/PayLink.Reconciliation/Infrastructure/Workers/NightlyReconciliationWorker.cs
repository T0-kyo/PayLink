using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Reconciliation.Application;
using PayLink.Reconciliation.Configurations;

namespace PayLink.Reconciliation.Infrastructure.Workers;

/// <summary>
/// Runs the nightly comparison (FR-26). Every poll it asks one question: is yesterday's business day
/// closed and not yet reconciled? If so it runs it for each configured biller. Re-runs are no-ops
/// because ReconciliationService skips a day that is already reconciled.
/// </summary>
internal sealed class NightlyReconciliationWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<ReconciliationSettings> options,
    TimeProvider clock,
    ILogger<NightlyReconciliationWorker> logger) : BackgroundService
{
    private readonly ReconciliationSettings _settings = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_settings.Enabled)
        {
            logger.LogInformation("Reconciliation is disabled in configuration; the nightly worker will not run.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            // Guardrail 7: top-level try/catch so a DB outage or a dead biller never crashes the host.
            try
            {
                await RunDueReconciliationsAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                if (stoppingToken.IsCancellationRequested || ex is OperationCanceledException)
                    break;

                logger.LogError(ex, "Error in the nightly reconciliation worker. Retrying on next poll...");
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(_settings.PollingIntervalSeconds), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task RunDueReconciliationsAsync(CancellationToken ct)
    {
        var zone = ResolveTimeZone();
        var localNow = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone);

        if (localNow.Hour < _settings.RunHourLocal)
            return;

        var businessDate = DateOnly.FromDateTime(localNow.DateTime).AddDays(-1);

        foreach (var billerCode in _settings.Billers)
        {
            if (string.IsNullOrWhiteSpace(billerCode))
                continue;

            using var scope = scopeFactory.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<ReconciliationService>();

            var result = await service.RunAsync(billerCode, businessDate, force: false, ct);

            if (result.AlreadyReconciled)
                continue;

            if (result.Status == Domain.SettlementFileStatus.Failed)
            {
                logger.LogWarning(
                    "Reconciliation for {BillerCode} on {BusinessDate} failed: {Error}",
                    billerCode, businessDate, result.Error);
                continue;
            }

            logger.LogInformation(
                "Nightly reconciliation for {BillerCode} on {BusinessDate}: {Lines} line(s), {Discrepancies} discrepancy(ies).",
                billerCode, businessDate, result.LineCount, result.DiscrepancyCount);
        }
    }

    private TimeZoneInfo ResolveTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(_settings.TimeZoneId);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            logger.LogWarning(ex, "Unknown time zone {TimeZoneId}; the nightly run will use UTC.", _settings.TimeZoneId);
            return TimeZoneInfo.Utc;
        }
    }
}
