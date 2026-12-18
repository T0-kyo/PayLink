namespace PayLink.BillerIntegration.Infrastructure.Adapters;

public interface ISettlementAdapter
{
    string BillerCode { get; }
    Task<string> GetSettlementFileAsync(DateTime date, CancellationToken ct = default);
}