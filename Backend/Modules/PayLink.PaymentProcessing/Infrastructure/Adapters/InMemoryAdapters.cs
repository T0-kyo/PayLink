using PayLink.Contracts.Billers;
using PayLink.Contracts.Fees;
using PayLink.Shared.ValueObjects;
using PayLink.Contracts.Wallet;


namespace PayLink.PaymentProcessing.Infrastructure.Adapters;

public class StubWallet : IWalletService
{
    public Task<bool> HoldFundsAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default) =>
        Task.FromResult(true);

    public Task CaptureHoldAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task ReleaseHoldAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default) =>
        Task.CompletedTask;
}

public class StubFeeCalculator : IFeeCalculator
{
    public Task<decimal> CalculateFeeAsync(string billerCode, decimal amount, Guid accountId, CancellationToken ct = default) =>
        Task.FromResult(5.00m);
}

public class StubBillerGateway : IBillerGateway
{
    public Task<Money> InquireAsync(string billerCode, string customerReference, CancellationToken ct = default) =>
        Task.FromResult(new Money(100.00m));

    public Task<BillerPaymentResult> PayAsync(Guid paymentId, string billerCode, string customerReference, Money amount, CancellationToken ct = default) =>
        Task.FromResult(new BillerPaymentResult(BillerPaymentOutcome.Completed, ExternalReference: $"EXT-{paymentId:N}"));

    public Task<BillerPaymentResult> CheckPaymentStatusAsync(Guid paymentId, string billerCode, CancellationToken ct = default) =>
        Task.FromResult(new BillerPaymentResult(BillerPaymentOutcome.Completed, ExternalReference: $"EXT-{paymentId:N}"));
}