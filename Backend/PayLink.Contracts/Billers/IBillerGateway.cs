using PayLink.Shared.ValueObjects;


namespace PayLink.Contracts.Billers;

public enum BillerPaymentOutcome
{
    Completed,
    Failed,
    Unknown
}

public record BillerPaymentResult(BillerPaymentOutcome Outcome, string? ExternalReference = null, string? FailureReason = null);

public interface IBillerGateway
{
    Task<Money> InquireAsync(string billerCode, string customerReference, CancellationToken ct = default);
    Task<BillerPaymentResult> PayAsync(Guid paymentId, string billerCode, string customerReference, Money amount, CancellationToken ct = default);
}