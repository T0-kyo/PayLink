namespace PayLink.Contracts.Billers;

public interface ISettlementGateway
{
    Task<string> FetchSettlementFileAsync(string billerCode, DateTime date, CancellationToken ct = default);
}