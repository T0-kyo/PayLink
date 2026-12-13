using PayLink.Contracts.Billers;


namespace PayLink.BillerIntegration.Infrastructure.Adapters;

public class TopUpNetAdapter : IBillerAdapter
{
    private readonly IHttpClientFactory _httpClientFactory;

    
    public TopUpNetAdapter(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    public string BillerCode => "TOPUP";

    public Task<decimal> InquireAsync(string customerReference, CancellationToken ct = default) => Task.FromResult(0m);

    public Task<BillerPaymentResult> PayAsync(Guid paymentId, string customerReference, decimal amount, CancellationToken ct = default) => Task.FromResult<BillerPaymentResult>(null!);

    public Task<string> GetSettlementFileAsync(DateTime date, CancellationToken ct = default) => Task.FromResult(string.Empty);
}