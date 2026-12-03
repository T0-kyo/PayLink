using PayLink.Api.Modules.PaymentProcessing.Domain.Fraud;

namespace PayLink.Api.Modules.PaymentProcessing.Application;

public record ProcessPaymentCommand(
    string IdempotencyKey,
    Guid AccountId,
    string BillerCode,
    string CustomerReference,
    decimal Amount,
    FraudCheckContext FraudContext);