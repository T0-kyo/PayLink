using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Data;
using PayLink.Contracts.Payments;
using PayLink.Contracts.Wallet;
using PayLink.PaymentProcessing.Domain;

namespace PayLink.PaymentProcessing.Infrastructure.BackgroundServices;

public class UnknownPaymentRetryService(
    IServiceScopeFactory scopeFactory,
    ILogger<UnknownPaymentRetryService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await ProcessDuePaymentsAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Error while retrying unknown payments.");
            }
        }
    }

    private async Task ProcessDuePaymentsAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var biller = scope.ServiceProvider.GetRequiredService<IBillerGateway>();
        var wallet = scope.ServiceProvider.GetRequiredService<IWalletService>();
        var publisher = scope.ServiceProvider.GetRequiredService<IPublisher>();

        var now = DateTime.UtcNow;

        var duePayments = await db.Set<Payment>()
            .Where(p => p.Status == PaymentStatus.Unknown
                     && p.NextRetryAt != null
                     && p.NextRetryAt <= now)
            .ToListAsync(ct);

        if (duePayments.Count == 0) return;

        foreach (var payment in duePayments)
        {
            var totalAmount = payment.Amount + payment.Fee;
            var result = await biller.CheckPaymentStatusAsync(payment.Id, payment.BillerCode, ct);

            switch (result.Outcome)
            {
                case BillerPaymentOutcome.Completed:
                    payment.MarkCompleted();
                    await wallet.CaptureHoldAsync(payment.AccountId, payment.Id, totalAmount, ct);
                    await publisher.Publish(
                        new PaymentCompletedEvent(
                            payment.Id,
                            payment.AccountId,
                            payment.BillerCode,
                            payment.Amount,
                            payment.Fee,
                            DateTimeOffset.UtcNow),
                        ct);
                    break;

                case BillerPaymentOutcome.Failed:
                    var reason = result.FailureReason ?? "Biller confirmed failure on retry.";
                    payment.MarkFailed(reason);
                    await wallet.ReleaseHoldAsync(payment.AccountId, payment.Id, totalAmount, ct);
                    payment.MarkRefunded();
                    await publisher.Publish(
                        new PaymentFailedEvent(
                            payment.Id,
                            payment.AccountId,
                            payment.BillerCode,
                            payment.Amount,
                            reason,
                            DateTimeOffset.UtcNow),
                        ct);
                    break;

                case BillerPaymentOutcome.Unknown:
                    payment.RecordUnknownRetry();
                    if (payment.NextRetryAt is null)
                    {
                        const string timeoutReason = "Biller status remained unknown after maximum retries.";
                        payment.MarkFailed(timeoutReason);
                        await wallet.ReleaseHoldAsync(payment.AccountId, payment.Id, totalAmount, ct);
                        payment.MarkRefunded();
                        await publisher.Publish(
                            new PaymentFailedEvent(
                                payment.Id,
                                payment.AccountId,
                                payment.BillerCode,
                                payment.Amount,
                                timeoutReason,
                                DateTimeOffset.UtcNow),
                            ct);
                    }
                    break;
            }
        }

        await db.SaveChangesAsync(ct);
    }
}