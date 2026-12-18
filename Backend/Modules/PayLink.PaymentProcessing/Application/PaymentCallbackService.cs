using Microsoft.Extensions.Logging;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Outbox;
using PayLink.Contracts.Payments;
using PayLink.Contracts.Wallet;
using PayLink.PaymentProcessing.Domain;
using PayLink.PaymentProcessing.Infrastructure.Persistence;
using System.Text.Json;
using PayLink.Contracts.Audit;


namespace PayLink.PaymentProcessing.Application;

public class PaymentCallbackService(
    IPaymentRepository repo,
    IWalletService wallet,
    IOutboxWriter outbox,
    ILogger<PaymentCallbackService> logger,
    IAuditLogger? audit = null) : IPaymentCallbackService
{
    public async Task HandleBillerCallbackAsync(
        Guid paymentId,
        BillerPaymentOutcome outcome,
        string? externalReference = null,
        string? failureReason = null,
        CancellationToken ct = default)
    {
        var payment = await repo.GetByIdAsync(paymentId, ct);

        if (payment is null)
        {
            logger.LogWarning("Callback received for unknown payment {PaymentId}", paymentId);
            return;
        }

        if (payment.Status != PaymentStatus.Unknown)
        {
            logger.LogWarning(
                "Callback ignored for payment {PaymentId} in status {Status}",
                payment.Id,
                payment.Status);
            return;
        }

        var totalAmount = payment.Amount.Amount + payment.Fee.Amount;

        switch (outcome)
        {
            case BillerPaymentOutcome.Completed:
                payment.MarkCompleted();
                payment.SetBillerReference(externalReference);
                await wallet.CaptureHoldAsync(payment.AccountId, payment.Id, totalAmount, ct);

                Record(AuditActions.PaymentCompleted, payment,
                    details: new { amount = payment.Amount.Amount, fee = payment.Fee.Amount, biller = payment.BillerCode });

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
                var reason = string.IsNullOrWhiteSpace(failureReason)
                    ? "Biller reported failure."
                    : failureReason;
                payment.MarkFailed(reason);
                payment.SetBillerReference(externalReference);
                await wallet.ReleaseHoldAsync(payment.AccountId, payment.Id, totalAmount, ct);
                payment.MarkRefunded();

                Record(AuditActions.PaymentFailed, payment, reason,
                    new { amount = payment.Amount.Amount, fee = payment.Fee.Amount, biller = payment.BillerCode });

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
                return;
        }

        await repo.SaveAsync(payment, ct);
    }

    /// <summary>FR-25: money movements are audited with who, when and why.</summary>
    private void Record(string action, Payment payment, string? reason = null, object? details = null) =>
        audit?.Record(new AuditRecord(
            action,
            AuditEntityTypes.Payment,
            payment.Id,
            reason,
            payment.AccountId,
            AuditActorKinds.Customer,
            details is null ? null : JsonSerializer.Serialize(details)));
}