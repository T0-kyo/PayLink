using PayLink.Shared.ValueObjects;


namespace PayLink.BillerIntegration.Infrastructure.Adapters;

public interface IInquiryAdapter
{
    string BillerCode { get; }
    Task<Money> InquireAsync(string customerReference, CancellationToken ct = default);
}