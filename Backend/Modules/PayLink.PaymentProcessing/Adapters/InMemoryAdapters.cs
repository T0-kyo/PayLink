using System.Collections.Concurrent;
using PayLink.PaymentProcessing.Domain;
using PayLink.PaymentProcessing.Ports;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Payments;
using PayLink.Contracts.Wallet;
using PayLink.Contracts.Fees;
using PayLink.Shared.ValueObjects;


namespace PayLink.PaymentProcessing.Adapters;

public class InMemoryPaymentRepository : IPaymentRepository
{
    private readonly ConcurrentDictionary<string, Payment> _store = new();

    public Task<Payment?> GetByIdempotencyKeyAsync(string key, CancellationToken ct = default) =>
        Task.FromResult(_store.TryGetValue(key, out var payment) ? payment : null);

    public Task SaveAsync(Payment payment, string idempotencyKey, CancellationToken ct = default)
    {
        _store[idempotencyKey] = payment;
        return Task.CompletedTask;
    }
}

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
}

public class StubEventPublisher : IEventPublisher
{
    public Task PublishCompletedAsync(PaymentCompletedEvent evt, CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task PublishFailedAsync(PaymentFailedEvent evt, CancellationToken ct = default) =>
        Task.CompletedTask;
}