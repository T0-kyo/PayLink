using PayLink.Contracts.Billers;
using PayLink.Contracts.Fees;
using PayLink.Shared.ValueObjects;
using PayLink.Contracts.Payments;
using PayLink.Contracts.Wallet;
using PayLink.PaymentProcessing.Domain;
using PayLink.PaymentProcessing.Domain.Fraud;
using PayLink.PaymentProcessing.Infrastructure.Persistence;
using PayLink.Contracts.Outbox;
using System.Text.Json;
using PayLink.Contracts.Audit;


namespace PayLink.PaymentProcessing.Application;

public class PaymentOrchestrator(
    IPaymentRepository repo,
    IFraudCheckHandler fraudChain,
    IWalletService wallet,
    IFeeCalculator fees,
    IBillerGateway biller,
    IOutboxWriter outbox,
    IAuditLogger? audit = null)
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
        var totalAmount = payment.Amount.Amount + payment.Fee.Amount;

        var held = await wallet.HoldFundsAsync(command.AccountId, payment.Id, totalAmount, ct);
        if (!held)
        {
            payment.MarkRejected("Insufficient funds.");
            await repo.SaveAsync(payment, ct);
            return payment;
        }

        payment.MarkFundsHeld();
        payment.MarkSentToBiller();

        Record(AuditActions.FundsHeld, payment, command.AccountId,
            details: new { amount = totalAmount, fee, biller = command.BillerCode });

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

                Record(AuditActions.PaymentCompleted, payment, command.AccountId,
                    details: new { amount = command.Amount.Amount, fee, biller = command.BillerCode });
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

                Record(AuditActions.PaymentFailed, payment, command.AccountId, reason,
                    new { amount = command.Amount.Amount, fee, biller = command.BillerCode });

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

                Record(AuditActions.PaymentUnknown, payment, command.AccountId,
                    "Biller did not answer in time; funds stay held.",
                    new { amount = command.Amount.Amount, fee, biller = command.BillerCode });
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

    /// <summary>FR-25: every money movement is written to the audit log in the same unit of work.</summary>
    private void Record(string action, Payment payment, Guid? actorAccountId, string? reason = null, object? details = null) =>
        audit?.Record(new AuditRecord(
            action,
            AuditEntityTypes.Payment,
            payment.Id,
            reason,
            actorAccountId,
            AuditActorKinds.Customer,
            details is null ? null : JsonSerializer.Serialize(details)));
}