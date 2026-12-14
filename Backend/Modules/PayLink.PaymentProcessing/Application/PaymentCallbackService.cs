using MediatR;
using Microsoft.Extensions.Logging;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Payments;
using PayLink.Contracts.Wallet;
using PayLink.PaymentProcessing.Domain;
using PayLink.PaymentProcessing.Infrastructure.Persistence;

namespace PayLink.PaymentProcessing.Application;

public class PaymentCallbackService(
    IPaymentRepository repo,
    IWalletService wallet,
    IPublisher mediator,
    ILogger<PaymentCallbackService> logger) : IPaymentCallbackService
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
                await mediator.Publish(
                    new PaymentCompletedEvent(
                        payment.Id,
                        payment.AccountId,
                        payment.BillerCode,
                        payment.Amount.Amount,
                        payment.Fee.Amount,
                        DateTimeOffset.UtcNow),
                    ct);
                break;

            case BillerPaymentOutcome.Failed:
                var reason = string.IsNullOrWhiteSpace(failureReason)
                    ? "Biller reported failure."
                    : failureReason;
                payment.MarkFailed(reason);
                payment.SetBillerReference(externalReference);
                await wallet.ReleaseHoldAsync(payment.AccountId, payment.Id, totalAmount, ct);
                payment.MarkRefunded();
                await mediator.Publish(
                    new PaymentFailedEvent(
                        payment.Id,
                        payment.AccountId,
                        payment.BillerCode,
                        payment.Amount.Amount,
                        reason,
                        DateTimeOffset.UtcNow),
                    ct);
                break;

            case BillerPaymentOutcome.Unknown:
                return;
        }

        await repo.SaveAsync(payment, ct);
    }
}