using PayLink.BillerIntegration.Infrastructure;
using PayLink.Contracts.Billers;
using PayLink.Shared.ValueObjects;


namespace PayLink.BillerIntegration.Application;

public class BillerGateway : IBillerGateway, ISettlementGateway
{
    private readonly BillerAdapterFactory _factory;

    public BillerGateway(BillerAdapterFactory factory)
    {
        _factory = factory;
    }

    public async Task<Money> InquireAsync(string billerCode, string customerReference, CancellationToken ct = default)
    {
        var adapter = _factory.GetInquiryAdapter(billerCode);
        return await adapter.InquireAsync(customerReference, ct);
    }

    public async Task<BillerPaymentResult> PayAsync(Guid paymentId, string billerCode, string customerReference, Money amount, CancellationToken ct = default)
    {
        var adapter = _factory.GetPaymentAdapter(billerCode);
        return await adapter.PayAsync(paymentId, customerReference, amount, ct);
    }

    public async Task<string> FetchSettlementFileAsync(string billerCode, DateTime date, CancellationToken ct = default)
    {
        var adapter = _factory.GetSettlementAdapter(billerCode);
        return await adapter.GetSettlementFileAsync(date, ct);
    }
}