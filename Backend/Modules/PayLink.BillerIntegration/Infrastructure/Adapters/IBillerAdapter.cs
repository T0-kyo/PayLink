using PayLink.Contracts.Billers;


namespace PayLink.BillerIntegration.Infrastructure.Adapters;

public interface IBillerAdapter
{
    string BillerCode { get; }
    Task<decimal> InquireAsync(string customerReference, CancellationToken ct = default);
    Task<BillerPaymentResult> PayAsync(Guid paymentId, string customerReference, decimal amount, CancellationToken ct = default);
    Task<string> GetSettlementFileAsync(DateTime date, CancellationToken ct = default);
}