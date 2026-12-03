namespace PayLink.Api.Modules.PaymentProcessing.Ports;

public interface IFeeCalculatorPort
{
    Task<decimal> CalculateFeeAsync(string billerCode, decimal amount, Guid accountId, CancellationToken ct = default);
}