namespace PayLink.Contracts.Fees;

public interface IFeeCalculator
{
    Task<decimal> CalculateFeeAsync(string billerCode, decimal amount, Guid accountId, CancellationToken ct = default);
}