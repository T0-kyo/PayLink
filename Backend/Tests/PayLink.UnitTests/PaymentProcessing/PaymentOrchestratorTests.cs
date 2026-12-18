using MediatR;
using PayLink.Contracts.Audit;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Fees;
using PayLink.Contracts.Outbox;
using PayLink.Contracts.Payments;
using PayLink.Contracts.Wallet;
using PayLink.PaymentProcessing.Application;
using PayLink.PaymentProcessing.Domain;
using PayLink.PaymentProcessing.Domain.Fraud;
using PayLink.Shared.ValueObjects;
using PayLink.PaymentProcessing.Infrastructure.Persistence;


namespace PayLink.Tests.PaymentProcessing;

public class PaymentOrchestratorTests
{
    [Fact]
    public async Task ProcessPayment_HappyPath_ShouldCompleteAndCaptureFunds()
    {
        var wallet = new FakeWalletPort(holdSucceeds: true);
        var fees = new FakeFeeCalculatorPort(fee: 10m);
        var biller = new FakeBillerGateway(BillerPaymentOutcome.Completed);
        var outbox = new FakeOutboxWriter();
        var repo = new FakePaymentRepository();
        var orchestrator = CreateOrchestrator(repo, wallet, fees, biller, outbox);

        var command = new ProcessPaymentCommand(
            IdempotencyKey: "key-123",
            AccountId: Guid.NewGuid(),
            BillerCode: "ELECTRO_CO",
            CustomerReference: "CUST-001",
            Amount: 350m);

        var fraudContext = new FraudCheckContext(false, true, 1, 0m, 350m);

        var result = await orchestrator.ProcessAsync(command, fraudContext);

        Assert.Equal(PaymentStatus.Completed, result.Status);
        Assert.Equal(1, wallet.HoldCalls);
        Assert.Equal(1, wallet.CaptureCalls);
        Assert.Equal(0, wallet.ReleaseCalls);
        Assert.Single(outbox.CompletedEvents);
    }

    [Fact]
    public async Task ProcessPayment_FraudRejected_ShouldRejectWithoutTouchingWallet()
    {
        var wallet = new FakeWalletPort(holdSucceeds: true);
        var biller = new FakeBillerGateway(BillerPaymentOutcome.Completed);
        var orchestrator = CreateOrchestrator(new FakePaymentRepository(), wallet, new FakeFeeCalculatorPort(5m), biller, new FakeOutboxWriter());

        var command = new ProcessPaymentCommand(
            IdempotencyKey: "fraud-1",
            AccountId: Guid.NewGuid(),
            BillerCode: "ELECTRO_CO",
            CustomerReference: "CUST-001",
            Amount: 200m);

        var fraudContext = new FraudCheckContext(IsAccountBlocked: true, false, 0, 0m, 200m);

        var result = await orchestrator.ProcessAsync(command, fraudContext);

        Assert.Equal(PaymentStatus.Rejected, result.Status);
        Assert.Equal(0, wallet.HoldCalls);
        Assert.Equal(0, biller.PayCalls);
    }

    [Fact]
    public async Task ProcessPayment_InsufficientFunds_ShouldRejectWithoutCallingBiller()
    {
        var wallet = new FakeWalletPort(holdSucceeds: false);
        var biller = new FakeBillerGateway(BillerPaymentOutcome.Completed);
        var orchestrator = CreateOrchestrator(new FakePaymentRepository(), wallet, new FakeFeeCalculatorPort(5m), biller, new FakeOutboxWriter());

        var command = new ProcessPaymentCommand(
            IdempotencyKey: "nsf-1",
            AccountId: Guid.NewGuid(),
            BillerCode: "ELECTRO_CO",
            CustomerReference: "CUST-001",
            Amount: 200m);

        var fraudContext = new FraudCheckContext(false, true, 1, 0m, 200m);

        var result = await orchestrator.ProcessAsync(command, fraudContext);

        Assert.Equal(PaymentStatus.Rejected, result.Status);
        Assert.Equal(1, wallet.HoldCalls);
        Assert.Equal(0, biller.PayCalls);
    }

    [Fact]
    public async Task ProcessPayment_BillerFailed_ShouldReleaseHoldAndRefund()
    {
        var wallet = new FakeWalletPort(holdSucceeds: true);
        var biller = new FakeBillerGateway(BillerPaymentOutcome.Failed, "Biller declined");
        var outbox = new FakeOutboxWriter();
        var orchestrator = CreateOrchestrator(new FakePaymentRepository(), wallet, new FakeFeeCalculatorPort(5m), biller, outbox);

        var command = new ProcessPaymentCommand(
            IdempotencyKey: "fail-1",
            AccountId: Guid.NewGuid(),
            BillerCode: "ELECTRO_CO",
            CustomerReference: "CUST-001",
            Amount: 200m);

        var fraudContext = new FraudCheckContext(false, true, 1, 0m, 200m);

        var result = await orchestrator.ProcessAsync(command, fraudContext);

        Assert.Equal(PaymentStatus.Refunded, result.Status);
        Assert.Equal(1, wallet.ReleaseCalls);
        Assert.Equal(0, wallet.CaptureCalls);
        Assert.Single(outbox.FailedEvents);
    }

    [Fact]
    public async Task ProcessPayment_CompletedPayment_WritesAuditEntriesForTheMoneyMovements()
    {
        var wallet = new FakeWalletPort(holdSucceeds: true);
        var biller = new FakeBillerGateway(BillerPaymentOutcome.Completed);
        var audit = new FakeAuditLogger();
        var accountId = Guid.NewGuid();
        var orchestrator = CreateOrchestrator(new FakePaymentRepository(), wallet,
            new FakeFeeCalculatorPort(2.5m), biller, new FakeOutboxWriter(), audit);

        var command = new ProcessPaymentCommand(
            IdempotencyKey: "audit-1",
            AccountId: accountId,
            BillerCode: "ELECTRO",
            CustomerReference: "CUST-001",
            Amount: 350m);

        await orchestrator.ProcessAsync(command, new FraudCheckContext(false, true, 1, 0m, 350m));

        Assert.Equal(2, audit.Records.Count);

        var held = audit.Records[0];
        Assert.Equal(AuditActions.FundsHeld, held.Action);
        Assert.Equal(AuditEntityTypes.Payment, held.EntityType);
        Assert.Equal(accountId, held.ActorAccountId);
        Assert.Equal(AuditActorKinds.Customer, held.ActorKind);
        Assert.Contains("352.5", held.Details);

        var completed = audit.Records[1];
        Assert.Equal(AuditActions.PaymentCompleted, completed.Action);
        Assert.Contains("ELECTRO", completed.Details);
    }

    [Fact]
    public async Task ProcessPayment_BillerUnknown_ShouldKeepFundsHeld()
    {
        var wallet = new FakeWalletPort(holdSucceeds: true);
        var biller = new FakeBillerGateway(BillerPaymentOutcome.Unknown);
        var outbox = new FakeOutboxWriter();
        var orchestrator = CreateOrchestrator(new FakePaymentRepository(), wallet, new FakeFeeCalculatorPort(5m), biller, outbox);

        var command = new ProcessPaymentCommand(
            IdempotencyKey: "unk-1",
            AccountId: Guid.NewGuid(),
            BillerCode: "ELECTRO_CO",
            CustomerReference: "CUST-001",
            Amount: 200m);

        var fraudContext = new FraudCheckContext(false, true, 1, 0m, 200m);

        var result = await orchestrator.ProcessAsync(command, fraudContext);

        Assert.Equal(PaymentStatus.Unknown, result.Status);
        Assert.Equal(0, wallet.CaptureCalls);
        Assert.Equal(0, wallet.ReleaseCalls);
        Assert.Empty(outbox.CompletedEvents);
        Assert.Empty(outbox.FailedEvents);

        // The customer must be told the payment is still being processed (hard case 2, FR-13).
        Assert.Single(outbox.UnknownEvents);
    }

    [Fact]
    public async Task ProcessPayment_AuditDetailsUseOneShapeForAmount()
    {
        // FundsHeld used to write a decimal while the other actions wrote the Money object, so
        // details->>'amount' was a number in some rows and an object in others.
        var wallet = new FakeWalletPort(holdSucceeds: true);
        var audit = new FakeAuditLogger();
        var orchestrator = CreateOrchestrator(new FakePaymentRepository(), wallet,
            new FakeFeeCalculatorPort(2.5m), new FakeBillerGateway(BillerPaymentOutcome.Unknown),
            new FakeOutboxWriter(), audit);

        var command = new ProcessPaymentCommand(
            IdempotencyKey: "audit-shape-1",
            AccountId: Guid.NewGuid(),
            BillerCode: "ELECTRO",
            CustomerReference: "CUST-001",
            Amount: 888.88m);

        await orchestrator.ProcessAsync(command, new FraudCheckContext(false, true, 1, 0m, 888.88m));

        Assert.Equal(2, audit.Records.Count);

        foreach (var record in audit.Records)
        {
            using var details = System.Text.Json.JsonDocument.Parse(record.Details!);
            var amount = details.RootElement.GetProperty("amount");
            Assert.Equal(System.Text.Json.JsonValueKind.Number, amount.ValueKind);
        }
    }

    private static PaymentOrchestrator CreateOrchestrator(
        IPaymentRepository repo,
        IWalletService wallet,
        IFeeCalculator fees,
        IBillerGateway biller,
        IOutboxWriter outbox,
        IAuditLogger? audit = null)
    {
        var fraud = new AccountBlockedHandler();
        fraud.SetNext(new VelocityHandler(5)).SetNext(new DailyLimitHandler(5000m, 30000m));
        return new PaymentOrchestrator(repo, fraud, wallet, fees, biller, outbox, audit);
    }

    // --- Lightweight Fakes ---
    private class FakePaymentRepository : IPaymentRepository
    {
        private readonly Dictionary<Guid, Payment> _store = new();

        public Task<Payment?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(_store.TryGetValue(id, out var p) ? p : null);

        public Task SaveAsync(Payment payment, CancellationToken ct = default)
        {
            _store[payment.Id] = payment;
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

        public Task<BillerPaymentResult> CheckPaymentStatusAsync(Guid paymentId, string billerCode, CancellationToken ct = default) =>
            Task.FromResult(new BillerPaymentResult(outcome, FailureReason: reason));
    }

    private class FakeAuditLogger : IAuditLogger
    {
        public List<AuditRecord> Records { get; } = [];

        public void Record(AuditRecord record) => Records.Add(record);
    }

    private class FakeOutboxWriter : IOutboxWriter
    {
        public List<PaymentCompletedEvent> CompletedEvents { get; } = [];
        public List<PaymentFailedEvent> FailedEvents { get; } = [];
        public List<PaymentUnknownEvent> UnknownEvents { get; } = [];

        public void Enqueue(INotification integrationEvent)
        {
            switch (integrationEvent)
            {
                case PaymentCompletedEvent completed:
                    CompletedEvents.Add(completed);
                    break;
                case PaymentFailedEvent failed:
                    FailedEvents.Add(failed);
                    break;
                case PaymentUnknownEvent unknown:
                    UnknownEvents.Add(unknown);
                    break;
            }
        }
    }
}