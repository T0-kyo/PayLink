using PayLink.PaymentProcessing.Domain;

namespace PayLink.PaymentProcessing.Application;

public record ProcessPaymentResult(
    Guid Id,
    Guid AccountId,
    string BillerCode,
    decimal Amount,
    string Status,
    string? FailureReason)
{
    public static ProcessPaymentResult FromPayment(Payment payment) => new(
        payment.Id,
        payment.AccountId,
        payment.BillerCode,
        payment.Amount.Amount,
        payment.Status.ToString(),
        payment.FailureReason);
}
