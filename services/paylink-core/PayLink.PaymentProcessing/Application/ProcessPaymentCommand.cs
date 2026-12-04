using PayLink.PaymentProcessing.Domain.Fraud;

namespace PayLink.PaymentProcessing.Application;

public record ProcessPaymentCommand(
    string IdempotencyKey,
    Guid AccountId,
    string BillerCode,
    string CustomerReference,
    decimal Amount,
    FraudCheckContext FraudContext);