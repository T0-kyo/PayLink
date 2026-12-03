namespace PayLink.Api.Modules.PaymentProcessing.Ports;

public interface IWalletPort
{
    Task<bool> HoldFundsAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default);
    Task CaptureHoldAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default);
    Task ReleaseHoldAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default);
}