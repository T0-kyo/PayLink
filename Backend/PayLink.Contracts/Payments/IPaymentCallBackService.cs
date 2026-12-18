using PayLink.Contracts.Billers;


namespace PayLink.Contracts.Payments;

public interface IPaymentCallbackService
{
    Task HandleBillerCallbackAsync(
        Guid paymentId,
        BillerPaymentOutcome outcome,
        string? externalReference = null,
        string? failureReason = null,
        CancellationToken ct = default);
}