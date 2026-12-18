using PayLink.Contracts.Billers;
using PayLink.Contracts.Fees;
using PayLink.Shared.ValueObjects;
using PayLink.Contracts.Payments;
using PayLink.Contracts.Wallet;
using PayLink.PaymentProcessing.Domain;
using PayLink.PaymentProcessing.Domain.Fraud;
using PayLink.PaymentProcessing.Infrastructure.Persistence;
using PayLink.Contracts.Outbox;


namespace PayLink.PaymentProcessing.Application;

public class PaymentOrchestrator(
    IPaymentRepository repo,
    IFraudCheckHandler fraudChain,
    IWalletService wallet,
    IFeeCalculator fees,
    IBillerGateway biller,
    IOutboxWriter outbox)
{
    public async Task<Payment> ProcessAsync(ProcessPaymentCommand command, FraudCheckContext fraudContext, CancellationToken ct = default)
    {
        var payment = new Payment(command.AccountId, command.BillerCode, command.Amount, command.CustomerReference);

        var fraudResult = fraudChain.Handle(fraudContext);
        if (!fraudResult.IsAllowed)
        {
            payment.MarkRejected(fraudResult.Reason ?? "Fraud check failed.");
            await repo.SaveAsync(payment, ct);
            return payment;
        }

        var fee = await fees.CalculateFeeAsync(command.BillerCode, command.Amount, command.AccountId, ct);
        payment.SetFee(fee);
        var totalAmount = command.Amount + fee;

        var held = await wallet.HoldFundsAsync(command.AccountId, payment.Id, totalAmount, ct);
        if (!held)
        {
            payment.MarkRejected("Insufficient funds.");
            await repo.SaveAsync(payment, ct);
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
                payment.SetBillerReference(billerResult.ExternalReference);
                await wallet.CaptureHoldAsync(command.AccountId, payment.Id, totalAmount, ct);
                outbox.Enqueue(
                    new PaymentCompletedEvent(
                        payment.Id,
                        command.AccountId,
                        command.BillerCode,
                        command.Amount,
                        fee,
                        DateTimeOffset.UtcNow));
                break;

            case BillerPaymentOutcome.Failed:
                var reason = billerResult.FailureReason ?? "Biller declined.";
                payment.MarkFailed(reason);
                payment.SetBillerReference(billerResult.ExternalReference);
                await wallet.ReleaseHoldAsync(command.AccountId, payment.Id, totalAmount, ct);
                payment.MarkRefunded();
                outbox.Enqueue(
                    new PaymentFailedEvent(
                        payment.Id,
                        command.AccountId,
                        command.BillerCode,
                        command.Amount,
                        reason,
                        DateTimeOffset.UtcNow));
                break;

            case BillerPaymentOutcome.Unknown:
                payment.MarkUnknown();
                outbox.Enqueue(
                    new PaymentUnknownEvent(
                        payment.Id,
                        command.AccountId,
                        command.BillerCode,
                        command.Amount,
                        DateTimeOffset.UtcNow));
                break;
        }

        await repo.SaveAsync(payment, ct);
        return payment;
    }
}