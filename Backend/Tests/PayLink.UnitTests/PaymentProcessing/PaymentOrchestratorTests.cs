using PayLink.PaymentProcessing.Application;
using PayLink.PaymentProcessing.Domain;
using PayLink.PaymentProcessing.Domain.Fraud;
using PayLink.PaymentProcessing.Ports;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Wallet;
using PayLink.Contracts.Payments;
using PayLink.Contracts.Fees;
using PayLink.Shared.ValueObjects;

namespace PayLink.Tests.PaymentProcessing;

public class PaymentOrchestratorTests
{
    [Fact]
    public async Task ProcessPayment_HappyPath_ShouldCompleteAndCaptureFunds()
    {
        var wallet = new FakeWalletPort(holdSucceeds: true);
        var fees = new FakeFeeCalculatorPort(fee: 10m);
        var biller = new FakeBillerGateway(BillerPaymentOutcome.Completed);
        var events = new FakeEventPublisher();
        var repo = new FakePaymentRepository();
        var orchestrator = CreateOrchestrator(repo, wallet, fees, biller, events);

        var command = new ProcessPaymentCommand(
            IdempotencyKey: "key-123",
            AccountId: Guid.NewGuid(),
            BillerCode: "ELECTRO_CO",
            CustomerReference: "CUST-001",
            Amount: 350m,
            FraudContext: new FraudCheckContext(false, true, 1, 0m, 350m));

        var result = await orchestrator.ProcessAsync(command);

        Assert.Equal(PaymentStatus.Completed, result.Status);
        Assert.Equal(1, wallet.HoldCalls);
        Assert.Equal(1, wallet.CaptureCalls);
        Assert.Equal(0, wallet.ReleaseCalls);
        Assert.Single(events.CompletedEvents);
    }

    [Fact]
    public async Task ProcessPayment_DuplicateIdempotencyKey_ShouldNotChargeTwice()
    {
        var wallet = new FakeWalletPort(holdSucceeds: true);
        var biller = new FakeBillerGateway(BillerPaymentOutcome.Completed);
        var repo = new FakePaymentRepository();
        var orchestrator = CreateOrchestrator(repo, wallet, new FakeFeeCalculatorPort(5m), biller, new FakeEventPublisher());

        var command = new ProcessPaymentCommand(
            IdempotencyKey: "dup-key-1",
            AccountId: Guid.NewGuid(),
            BillerCode: "ELECTRO_CO",
            CustomerReference: "CUST-001",
            Amount: 200m,
            FraudContext: new FraudCheckContext(false, true, 1, 0m, 200m));

        var first = await orchestrator.ProcessAsync(command);
        var second = await orchestrator.ProcessAsync(command);

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1, wallet.HoldCalls);
        Assert.Equal(1, biller.PayCalls);
    }

    [Fact]
    public async Task ProcessPayment_FraudRejected_ShouldRejectWithoutTouchingWallet()
    {
        var wallet = new FakeWalletPort(holdSucceeds: true);
        var biller = new FakeBillerGateway(BillerPaymentOutcome.Completed);
        var orchestrator = CreateOrchestrator(new FakePaymentRepository(), wallet, new FakeFeeCalculatorPort(5m), biller, new FakeEventPublisher());

        var command = new ProcessPaymentCommand(
            IdempotencyKey: "fraud-1",
            AccountId: Guid.NewGuid(),
            BillerCode: "ELECTRO_CO",
            CustomerReference: "CUST-001",
            Amount: 200m,
            FraudContext: new FraudCheckContext(IsAccountBlocked: true, false, 0, 0m, 200m));

        var result = await orchestrator.ProcessAsync(command);

        Assert.Equal(PaymentStatus.Rejected, result.Status);
        Assert.Equal(0, wallet.HoldCalls);
        Assert.Equal(0, biller.PayCalls);
    }

    [Fact]
    public async Task ProcessPayment_InsufficientFunds_ShouldRejectWithoutCallingBiller()
    {
        var wallet = new FakeWalletPort(holdSucceeds: false);
        var biller = new FakeBillerGateway(BillerPaymentOutcome.Completed);
        var orchestrator = CreateOrchestrator(new FakePaymentRepository(), wallet, new FakeFeeCalculatorPort(5m), biller, new FakeEventPublisher());

        var command = new ProcessPaymentCommand(
            IdempotencyKey: "nsf-1",
            AccountId: Guid.NewGuid(),
            BillerCode: "ELECTRO_CO",
            CustomerReference: "CUST-001",
            Amount: 200m,
            FraudContext: new FraudCheckContext(false, true, 1, 0m, 200m));

        var result = await orchestrator.ProcessAsync(command);

        Assert.Equal(PaymentStatus.Rejected, result.Status);
        Assert.Equal(1, wallet.HoldCalls);
        Assert.Equal(0, biller.PayCalls);
    }

    [Fact]
    public async Task ProcessPayment_BillerFailed_ShouldReleaseHoldAndRefund()
    {
        var wallet = new FakeWalletPort(holdSucceeds: true);
        var biller = new FakeBillerGateway(BillerPaymentOutcome.Failed, "Biller declined");
        var events = new FakeEventPublisher();
        var orchestrator = CreateOrchestrator(new FakePaymentRepository(), wallet, new FakeFeeCalculatorPort(5m), biller, events);

        var command = new ProcessPaymentCommand(
            IdempotencyKey: "fail-1",
            AccountId: Guid.NewGuid(),
            BillerCode: "ELECTRO_CO",
            CustomerReference: "CUST-001",
            Amount: 200m,
            FraudContext: new FraudCheckContext(false, true, 1, 0m, 200m));

        var result = await orchestrator.ProcessAsync(command);

        Assert.Equal(PaymentStatus.Refunded, result.Status);
        Assert.Equal(1, wallet.ReleaseCalls);
        Assert.Equal(0, wallet.CaptureCalls);
        Assert.Single(events.FailedEvents);
    }

    [Fact]
    public async Task ProcessPayment_BillerUnknown_ShouldKeepFundsHeld()
    {
        var wallet = new FakeWalletPort(holdSucceeds: true);
        var biller = new FakeBillerGateway(BillerPaymentOutcome.Unknown);
        var orchestrator = CreateOrchestrator(new FakePaymentRepository(), wallet, new FakeFeeCalculatorPort(5m), biller, new FakeEventPublisher());

        var command = new ProcessPaymentCommand(
            IdempotencyKey: "unk-1",
            AccountId: Guid.NewGuid(),
            BillerCode: "ELECTRO_CO",
            CustomerReference: "CUST-001",
            Amount: 200m,
            FraudContext: new FraudCheckContext(false, true, 1, 0m, 200m));

        var result = await orchestrator.ProcessAsync(command);

        Assert.Equal(PaymentStatus.Unknown, result.Status);
        Assert.Equal(0, wallet.CaptureCalls);
        Assert.Equal(0, wallet.ReleaseCalls);
    }

    private static PaymentOrchestrator CreateOrchestrator(
        IPaymentRepository repo,
        IWalletService wallet,
        IFeeCalculator fees,
        IBillerGateway biller,
        IEventPublisher events)
    {
        var fraud = new AccountBlockedHandler();
        fraud.SetNext(new VelocityHandler(5)).SetNext(new DailyLimitHandler(5000m, 30000m));
        return new PaymentOrchestrator(repo, fraud, wallet, fees, biller, events);
    }

    // --- Lightweight Fakes ---
    private class FakePaymentRepository : IPaymentRepository
    {
        private readonly Dictionary<string, Payment> _byKey = new();
        public Task<Payment?> GetByIdempotencyKeyAsync(string key, CancellationToken ct = default) =>
            Task.FromResult(_byKey.TryGetValue(key, out var p) ? p : null);
        public Task SaveAsync(Payment payment, string idempotencyKey, CancellationToken ct = default)
        {
            _byKey[idempotencyKey] = payment;
            return Task.CompletedTask;
        }
    }

    private class FakeWalletPort(bool holdSucceeds) : IWalletService
    {
        public int HoldCalls { get; private set; }
        public int CaptureCalls { get; private set; }
        public int ReleaseCalls { get; private set; }

        public Task<bool> HoldFundsAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default)
        {
            HoldCalls++;
            return Task.FromResult(holdSucceeds);
        }
        public Task CaptureHoldAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default)
        {
            CaptureCalls++;
            return Task.CompletedTask;
        }
        public Task ReleaseHoldAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default)
        {
            ReleaseCalls++;
            return Task.CompletedTask;
        }
    }

    private class FakeFeeCalculatorPort(decimal fee) : IFeeCalculator
    {
        public Task<decimal> CalculateFeeAsync(string billerCode, decimal amount, Guid accountId, CancellationToken ct = default) =>
            Task.FromResult(fee);
    }

    private class FakeBillerGateway(BillerPaymentOutcome outcome, string? reason = null) : IBillerGateway
    {
        public int PayCalls { get; private set; }
        public Task<Money> InquireAsync(string billerCode, string customerReference, CancellationToken ct = default) =>
            Task.FromResult(new Money(100m));
        public Task<BillerPaymentResult> PayAsync(Guid paymentId, string billerCode, string customerReference, Money amount, CancellationToken ct = default)
        {
            PayCalls++;
            return Task.FromResult(new BillerPaymentResult(outcome, FailureReason: reason));
        }
    }

    private class FakeEventPublisher : IEventPublisher
    {
        public List<PaymentCompletedEvent> CompletedEvents { get; } = [];
        public List<PaymentFailedEvent> FailedEvents { get; } = [];
        public Task PublishCompletedAsync(PaymentCompletedEvent evt, CancellationToken ct = default) { CompletedEvents.Add(evt); return Task.CompletedTask; }
        public Task PublishFailedAsync(PaymentFailedEvent evt, CancellationToken ct = default) { FailedEvents.Add(evt); return Task.CompletedTask; }
    }
}