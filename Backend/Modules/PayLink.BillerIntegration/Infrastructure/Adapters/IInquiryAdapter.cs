namespace PayLink.BillerIntegration.Infrastructure.Adapters;

public interface IInquiryAdapter
{
    string BillerCode { get; }
    Task<decimal> InquireAsync(string customerReference, CancellationToken ct = default);
}