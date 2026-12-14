using PayLink.PaymentProcessing.Domain.Fraud;
using PayLink.PaymentProcessing.Domain;
using PayLink.PaymentProcessing.Ports;
using PayLink.Contracts.Payments;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Wallet;
using PayLink.Contracts.Fees;
using PayLink.Shared.ValueObjects;


namespace PayLink.PaymentProcessing.Application;

public class PaymentOrchestrator(
    IPaymentRepository repo,
    IFraudCheckHandler fraudChain,
    IWalletService wallet,
    IFeeCalculator fees,
    IBillerGateway biller,
    IEventPublisher events)
{
    public async Task<Payment> ProcessAsync(ProcessPaymentCommand command, CancellationToken ct = default)
    {
        var existing = await repo.GetByIdempotencyKeyAsync(command.IdempotencyKey, ct);
        if (existing is not null)
            return existing;

        var payment = new Payment(command.AccountId, command.BillerCode, command.Amount);

        var fraudResult = fraudChain.Handle(command.FraudContext);
        if (!fraudResult.IsAllowed)
        {
            payment.MarkRejected(fraudResult.Reason ?? "Fraud check failed.");
            await repo.SaveAsync(payment, command.IdempotencyKey, ct);
            return payment;
        }

        var fee = await fees.CalculateFeeAsync(command.BillerCode, command.Amount, command.AccountId, ct);
        var totalAmount = command.Amount + fee;

        var held = await wallet.HoldFundsAsync(command.AccountId, payment.Id, totalAmount, ct);
        if (!held)
        {
            payment.MarkRejected("Insufficient funds.");
            await repo.SaveAsync(payment, command.IdempotencyKey, ct);
            return payment;
        }

        payment.MarkFundsHeld();
        payment.MarkSentToBiller();

        var billerResult = await biller.PayAsync(
            payment.Id,
            command.BillerCode,
            command.CustomerReference,
            new Money(command.Amount),
            ct);

        switch (billerResult.Outcome)
        {
            case BillerPaymentOutcome.Completed:
                payment.MarkCompleted();
                await wallet.CaptureHoldAsync(command.AccountId, payment.Id, totalAmount, ct);
                await events.PublishCompletedAsync(
                    new PaymentCompletedEvent(
                        payment.Id,
                        command.AccountId,
                        command.BillerCode,
                        command.Amount,
                        fee,
                        DateTimeOffset.UtcNow),
                    ct);
                break;

            case BillerPaymentOutcome.Failed:
                var reason = billerResult.FailureReason ?? "Biller declined.";
                payment.MarkFailed(reason);
                await wallet.ReleaseHoldAsync(command.AccountId, payment.Id, totalAmount, ct);
                payment.MarkRefunded();
                await events.PublishFailedAsync(
                    new PaymentFailedEvent(
                        payment.Id,
                        command.AccountId,
                        command.BillerCode,
                        command.Amount,
                        reason,
                        DateTimeOffset.UtcNow),
                    ct);
                break;

            case BillerPaymentOutcome.Unknown:
                payment.MarkUnknown();
                break;
        }

        await repo.SaveAsync(payment, command.IdempotencyKey, ct);
        return payment;
    }
}