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
    Task<decimal> InquireAsync(string billerCode, string customerReference, CancellationToken ct = default);
    Task<BillerPaymentResult> PayAsync(Guid paymentId, string billerCode, string customerReference, decimal amount, CancellationToken ct = default);
    Task<BillerPaymentResult> CheckPaymentStatusAsync(Guid paymentId, string billerCode, CancellationToken ct = default);
}