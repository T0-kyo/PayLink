using PayLink.Contracts.Fees;
using PayLink.Contracts.Wallet;
using PayLink.Shared.ValueObjects;


namespace PayLink.PaymentProcessing.Infrastructure.Adapters;

public class StubWallet : IWalletService
{
    public Task HoldAsync(Guid walletId, Money amount, string reference, CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task ReleaseAsync(Guid walletId, Money amount, string reference, CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task DebitAsync(Guid walletId, Money amount, string reference, CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task<bool> HoldFundsAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default) =>
        Task.FromResult(true);

    public Task CaptureHoldAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task ReleaseHoldAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task CreditAsync(
        Guid walletId,
        Money amount,
        string reference,
        CreditType type = CreditType.Standard,
        CancellationToken ct = default) =>
        Task.CompletedTask;
}

public class StubFeeCalculator : IFeeCalculator
{
    public Task<decimal> CalculateFeeAsync(string billerCode, decimal amount, Guid accountId, CancellationToken ct = default) =>
        Task.FromResult(5.00m);
}