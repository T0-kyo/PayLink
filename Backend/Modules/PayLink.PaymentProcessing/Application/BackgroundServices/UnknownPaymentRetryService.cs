using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Audit;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Data;
using PayLink.Contracts.Outbox;
using PayLink.Contracts.Payments;
using PayLink.Contracts.Wallet;
using PayLink.PaymentProcessing.Configurations;
using PayLink.PaymentProcessing.Domain;
using PayLink.PaymentProcessing.Infrastructure.Persistence;

namespace PayLink.PaymentProcessing.Infrastructure.BackgroundServices;

public class UnknownPaymentRetryService(
    IServiceScopeFactory scopeFactory,
    IOptions<UnknownRetrySettings> settings,
    ILogger<UnknownPaymentRetryService> logger) : BackgroundService
{
    private readonly UnknownRetrySettings _settings = settings.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_settings.PollingIntervalSeconds));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await ProcessDuePaymentsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error while retrying unknown payments.");
            }
        }
    }

    private async Task ProcessDuePaymentsAsync(CancellationToken ct)
    {
        List<Guid> dueIds;

        using (var scope = scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

            dueIds = await db.Set<Payment>()
                .Where(p => p.Status == PaymentStatus.Unknown
                         && p.NextRetryAt != null
                         && p.NextRetryAt <= DateTime.UtcNow)
                .OrderBy(p => p.NextRetryAt)
                .Select(p => p.Id)
                .Take(_settings.BatchSize)
                .ToListAsync(ct);
        }

        foreach (var paymentId in dueIds)
        {
            try
            {
                await RetryPaymentAsync(paymentId, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to retry unknown payment {PaymentId}", paymentId);
            }
        }
    }

    private async Task RetryPaymentAsync(Guid paymentId, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IPaymentRepository>();
        var biller = scope.ServiceProvider.GetRequiredService<IBillerGateway>();
        var wallet = scope.ServiceProvider.GetRequiredService<IWalletService>();
        var outbox = scope.ServiceProvider.GetRequiredService<IOutboxWriter>();
        var audit = scope.ServiceProvider.GetService<IAuditLogger>();

        var payment = await repo.GetByIdAsync(paymentId, ct);

        // Defensive re-check (state could have changed between query and here)
        if (payment is null
            || payment.Status != PaymentStatus.Unknown
            || payment.NextRetryAt is null
            || payment.NextRetryAt > DateTime.UtcNow)
        {
            return;
        }

        var totalAmount = payment.Amount.Amount + payment.Fee.Amount;

        var result = await biller.PayAsync(
            payment.Id,
            payment.BillerCode,
            payment.CustomerReference,
            payment.Amount,
            ct);

        switch (result.Outcome)
        {
            case BillerPaymentOutcome.Completed:
                payment.MarkCompleted();
                payment.SetBillerReference(result.ExternalReference);
                await wallet.CaptureHoldAsync(payment.AccountId, payment.Id, totalAmount, ct);
                audit?.Record(new AuditRecord(
                    AuditActions.PaymentCompleted,
                    AuditEntityTypes.Payment,
                    payment.Id,
                    "Payment confirmed on Unknown retry.",
                    payment.AccountId,
                    AuditActorKinds.System,
                    JsonSerializer.Serialize(new { amount = payment.Amount.Amount, fee = payment.Fee.Amount, biller = payment.BillerCode, retryCount = payment.RetryCount })));
                outbox.Enqueue(
                    new PaymentCompletedEvent(
                        payment.Id,
                        payment.AccountId,
                        payment.BillerCode,
                        payment.Amount.Amount,
                        payment.Fee.Amount,
                        DateTimeOffset.UtcNow));
                break;

            case BillerPaymentOutcome.Failed:
                var reason = result.FailureReason ?? "Biller confirmed failure on retry.";
                payment.MarkFailed(reason);
                payment.SetBillerReference(result.ExternalReference);
                await wallet.ReleaseHoldAsync(payment.AccountId, payment.Id, totalAmount, ct);
                payment.MarkRefunded();
                audit?.Record(new AuditRecord(
                    AuditActions.PaymentFailed,
                    AuditEntityTypes.Payment,
                    payment.Id,
                    reason,
                    payment.AccountId,
                    AuditActorKinds.System,
                    JsonSerializer.Serialize(new { amount = payment.Amount.Amount, fee = payment.Fee.Amount, biller = payment.BillerCode, retryCount = payment.RetryCount })));
                outbox.Enqueue(
                    new PaymentFailedEvent(
                        payment.Id,
                        payment.AccountId,
                        payment.BillerCode,
                        payment.Amount.Amount,
                        reason,
                        DateTimeOffset.UtcNow));
                break;

            case BillerPaymentOutcome.Unknown:
                payment.RecordUnknownRetry();
                if (payment.NextRetryAt is null)
                {
                    // Do NOT refund automatically — reconciliation (settlement file) resolves it.
                    logger.LogWarning(
                        "Payment {PaymentId} remained Unknown after {RetryCount} retries; waiting for reconciliation.",
                        payment.Id,
                        payment.RetryCount);
                }
                break;
        }

        await repo.SaveAsync(payment, ct);
    }
}