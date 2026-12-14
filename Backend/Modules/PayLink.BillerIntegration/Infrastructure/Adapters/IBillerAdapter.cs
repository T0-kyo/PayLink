using PayLink.Contracts.Billers;
using PayLink.Shared.ValueObjects;


namespace PayLink.BillerIntegration.Infrastructure.Adapters;

public interface IBillerAdapter
{
    string BillerCode { get; }
    Task<BillerPaymentResult> PayAsync(Guid paymentId, string customerReference, Money amount, CancellationToken ct = default);
}