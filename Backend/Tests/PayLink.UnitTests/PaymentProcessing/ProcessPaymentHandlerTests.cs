using MediatR;
using Microsoft.Extensions.Options;
using Moq;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Data;
using PayLink.Contracts.Fees;
using PayLink.Contracts.Outbox;
using PayLink.Contracts.Wallet;
using PayLink.PaymentProcessing.Application;
using PayLink.PaymentProcessing.Configurations;
using PayLink.PaymentProcessing.Domain;
using PayLink.PaymentProcessing.Domain.Fraud;
using PayLink.PaymentProcessing.Infrastructure.Persistence;
using PayLink.Shared.Entities;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;
using PayLink.UnitTests.Support;

namespace PayLink.Tests.PaymentProcessing;

public class ProcessPaymentHandlerTests
{
    [Fact]
    public async Task Handle_PermittedPayment_ValidatesCatalogAndProcessesPayment()
    {
        var catalog = new Mock<IBillerCatalogService>();
        catalog.Setup(c => c.EnsurePaymentAllowedAsync(
                "ELECTRO",
                It.Is<Money>(m => m.Amount == 350m),
                "METER-001",
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var db = new FakeDbContext().RegisterSet(new List<Payment>());
        var repo = new FakePaymentRepository();
        var wallet = new FakeWalletPort();
        var biller = new FakeBillerGateway();
        var handler = CreateHandler(catalog.Object, db, repo, wallet, biller);

        var command = new ProcessPaymentCommand(
            IdempotencyKey: "pay-1",
            AccountId: Guid.NewGuid(),
            BillerCode: "ELECTRO",
            CustomerReference: "METER-001",
            Amount: 350m);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed.ToString(), result.Status);
        Assert.Equal("ELECTRO", result.BillerCode);
        Assert.Equal(350m, result.Amount);
        Assert.Null(result.FailureReason);
        catalog.Verify(c => c.EnsurePaymentAllowedAsync(
            "ELECTRO",
            It.Is<Money>(m => m.Amount == 350m),
            "METER-001",
            It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(1, wallet.HoldCalls);
        Assert.Equal(1, wallet.CaptureCalls);
        Assert.Equal(1, biller.PayCalls);
        Assert.Equal(1, repo.SaveCalls);
    }

    [Fact]
    public async Task Handle_InactiveBiller_RejectsBeforeFraudChecksAndProcessing()
    {
        var catalog = new Mock<IBillerCatalogService>();
        catalog.Setup(c => c.EnsurePaymentAllowedAsync(
                It.IsAny<string>(),
                It.IsAny<Money>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DomainException("Biller 'ELECTRO' is currently disabled."));

        var db = new Mock<IApplicationDbContext>();
        var repo = new FakePaymentRepository();
        var wallet = new FakeWalletPort();
        var biller = new FakeBillerGateway();
        var handler = CreateHandler(catalog.Object, db.Object, repo, wallet, biller);

        var command = new ProcessPaymentCommand(
            IdempotencyKey: "pay-inactive",
            AccountId: Guid.NewGuid(),
            BillerCode: "ELECTRO",
            CustomerReference: "METER-001",
            Amount: 350m);

        var ex = await Assert.ThrowsAsync<DomainException>(() => handler.Handle(command, CancellationToken.None));

        Assert.Contains("disabled", ex.Message);
        db.Verify(d => d.Set<Payment>(), Times.Never);
        Assert.Equal(0, wallet.HoldCalls);
        Assert.Equal(0, biller.PayCalls);
        Assert.Equal(0, repo.SaveCalls);
    }

    [Fact]
    public async Task Handle_OutOfRangeAmount_RejectsBeforeFraudChecksAndProcessing()
    {
        var catalog = new Mock<IBillerCatalogService>();
        catalog.Setup(c => c.EnsurePaymentAllowedAsync(
                It.IsAny<string>(),
                It.IsAny<Money>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DomainException("Amount must be between 5.00 and 10000.00 EGP for ELECTRO."));

        var db = new Mock<IApplicationDbContext>();
        var repo = new FakePaymentRepository();
        var wallet = new FakeWalletPort();
        var biller = new FakeBillerGateway();
        var handler = CreateHandler(catalog.Object, db.Object, repo, wallet, biller);

        var command = new ProcessPaymentCommand(
            IdempotencyKey: "pay-range",
            AccountId: Guid.NewGuid(),
            BillerCode: "ELECTRO",
            CustomerReference: "METER-001",
            Amount: 2m);

        var ex = await Assert.ThrowsAsync<DomainException>(() => handler.Handle(command, CancellationToken.None));

        Assert.Contains("between 5.00 and 10000.00", ex.Message);
        db.Verify(d => d.Set<Payment>(), Times.Never);
        Assert.Equal(0, wallet.HoldCalls);
        Assert.Equal(0, biller.PayCalls);
        Assert.Equal(0, repo.SaveCalls);
    }

    [Fact]
    public async Task Handle_PaymentMadeBeforeCairoMidnight_DoesNotCountAgainstTodaysLimit()
    {
        var catalog = new Mock<IBillerCatalogService>();
        catalog.Setup(c => c.EnsurePaymentAllowedAsync(
                It.IsAny<string>(), It.IsAny<Money>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var accountId = Guid.NewGuid();

        // 21:30 UTC on 18 Dec is 23:30 Cairo on 18 Dec - yesterday's business day.
        // The clock is 22:30 UTC on 18 Dec, i.e. 00:30 Cairo on 19 Dec.
        var yesterday = CreatePaymentCreatedAt(accountId, 4000m, new DateTime(2026, 12, 18, 21, 30, 0, DateTimeKind.Utc));
        var db = new FakeDbContext().RegisterSet(new List<Payment> { yesterday });
        var repo = new FakePaymentRepository();
        var wallet = new FakeWalletPort();
        var biller = new FakeBillerGateway();
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 18, 22, 30, 0, TimeSpan.Zero));

        var handler = CreateHandler(catalog.Object, db, repo, wallet, biller, clock, isVerified: false);

        var command = new ProcessPaymentCommand(
            IdempotencyKey: "pay-cairo-midnight",
            AccountId: accountId,
            BillerCode: "ELECTRO",
            CustomerReference: "METER-002",
            Amount: 4000m);

        var result = await handler.Handle(command, CancellationToken.None);

        // Basic daily limit is 5000. The 4000 spent at 23:30 yesterday belongs to the previous
        // Cairo business day, so 4000 today is allowed; counting it (the old UTC-midnight window)
        // rejected this payment.
        Assert.Equal(PaymentStatus.Completed.ToString(), result.Status);
    }

    [Fact]
    public async Task Handle_PaymentMadeAfterCairoMidnight_CountsAgainstTodaysLimit()
    {
        var catalog = new Mock<IBillerCatalogService>();
        catalog.Setup(c => c.EnsurePaymentAllowedAsync(
                It.IsAny<string>(), It.IsAny<Money>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var accountId = Guid.NewGuid();

        // 22:05 UTC on 18 Dec is 00:05 Cairo on 19 Dec - the same business day as "now".
        var earlierToday = CreatePaymentCreatedAt(accountId, 4000m, new DateTime(2026, 12, 18, 22, 5, 0, DateTimeKind.Utc));
        var db = new FakeDbContext().RegisterSet(new List<Payment> { earlierToday });
        var repo = new FakePaymentRepository();
        var wallet = new FakeWalletPort();
        var biller = new FakeBillerGateway();
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 18, 22, 30, 0, TimeSpan.Zero));

        var handler = CreateHandler(catalog.Object, db, repo, wallet, biller, clock, isVerified: false);

        var command = new ProcessPaymentCommand(
            IdempotencyKey: "pay-cairo-after-midnight",
            AccountId: accountId,
            BillerCode: "ELECTRO",
            CustomerReference: "METER-003",
            Amount: 4000m);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Equal(PaymentStatus.Rejected.ToString(), result.Status);
        Assert.Contains("Daily limit", result.FailureReason);
        Assert.Equal(0, wallet.HoldCalls);
    }

    private static ProcessPaymentHandler CreateHandler(
        IBillerCatalogService catalog,
        IApplicationDbContext db,
        IPaymentRepository repo,
        IWalletService wallet,
        IBillerGateway biller,
        TimeProvider? clock = null,
        bool isVerified = true)
    {
        var fraud = new AccountBlockedHandler();
        fraud.SetNext(new VelocityHandler(5)).SetNext(new DailyLimitHandler(5000m, 30000m));

        var orchestrator = new PaymentOrchestrator(
            repo,
            fraud,
            wallet,
            new FakeFeeCalculator(),
            biller,
            new FakeOutboxWriter());

        return new ProcessPaymentHandler(
            orchestrator,
            db,
            new FakeAccountLookupService(isVerified),
            catalog,
            Options.Create(new FraudSettings
            {
                MaxPaymentsPerMinute = 5,
                BasicDailyLimit = 5000m,
                VerifiedDailyLimit = 30000m,
                TimeZoneId = "Africa/Cairo"
            }),
            clock ?? TimeProvider.System);
    }

    private static Payment CreatePaymentCreatedAt(Guid accountId, decimal amount, DateTime createdAtUtc)
    {
        var payment = new Payment(accountId, "ELECTRO", new Money(amount), "METER-OLD");
        typeof(BaseEntity).GetProperty(nameof(BaseEntity.CreatedAt))!
            .GetSetMethod(nonPublic: true)!
            .Invoke(payment, [createdAtUtc]);
        return payment;
    }

    private sealed class FakeAccountLookupService(bool isVerified = true) : IAccountLookupService
    {
        public Task<AccountWalletSummary?> GetByIdAsync(Guid accountId, CancellationToken ct = default) =>
            Task.FromResult<AccountWalletSummary?>(new AccountWalletSummary(
                accountId,
                Guid.NewGuid(),
                "Customer",
                IsBlocked: false,
                IsVerified: isVerified));
    }

    private sealed class FakePaymentRepository : IPaymentRepository
    {
        private readonly Dictionary<Guid, Payment> _store = new();
        public int SaveCalls { get; private set; }

        public Task<Payment?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(_store.TryGetValue(id, out var p) ? p : null);

        public Task SaveAsync(Payment payment, CancellationToken ct = default)
        {
            SaveCalls++;
            _store[payment.Id] = payment;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeWalletPort : IWalletService
    {
        public int HoldCalls { get; private set; }
        public int CaptureCalls { get; private set; }

        public Task<bool> HoldFundsAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default)
        {
            HoldCalls++;
            return Task.FromResult(true);
        }

        public Task CaptureHoldAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default)
        {
            CaptureCalls++;
            return Task.CompletedTask;
        }

        public Task ReleaseHoldAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default) =>
            Task.CompletedTask;
    }

    private sealed class FakeFeeCalculator : IFeeCalculator
    {
        public Task<decimal> CalculateFeeAsync(string billerCode, decimal amount, Guid accountId, CancellationToken ct = default) =>
            Task.FromResult(2.50m);
    }

    private sealed class FakeBillerGateway : IBillerGateway
    {
        public int PayCalls { get; private set; }

        public Task<Money> InquireAsync(string billerCode, string customerReference, CancellationToken ct = default) =>
            Task.FromResult(new Money(100m));

        public Task<BillerPaymentResult> PayAsync(Guid paymentId, string billerCode, string customerReference, Money amount, CancellationToken ct = default)
        {
            PayCalls++;
            return Task.FromResult(new BillerPaymentResult(BillerPaymentOutcome.Completed, "EXT-1"));
        }
    }

    private sealed class FakeOutboxWriter : IOutboxWriter
    {
        public void Enqueue(INotification integrationEvent) { }
    }
}
