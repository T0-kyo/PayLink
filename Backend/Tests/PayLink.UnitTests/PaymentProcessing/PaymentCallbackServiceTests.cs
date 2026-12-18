using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Outbox;
using PayLink.Contracts.Payments;
using PayLink.Contracts.Wallet;
using PayLink.PaymentProcessing.Application;
using PayLink.PaymentProcessing.Domain;
using PayLink.PaymentProcessing.Infrastructure.Persistence;
using PayLink.Shared.ValueObjects;
using Xunit;

namespace PayLink.Tests.PaymentProcessing;

public class PaymentCallbackServiceTests
{
    private static readonly Guid AccountId = Guid.NewGuid();
    private const string BillerCode = "TOPUP";

    [Fact]
    public async Task HandleBillerCallbackAsync_WhenPaymentNotFound_DoesNothing()
    {
        // Arrange
        var repo = new FakePaymentRepository();
        var wallet = new FakeWalletPort();
        var outbox = new FakeOutboxWriter();
        var service = CreateService(repo, wallet, outbox);

        // Act
        await service.HandleBillerCallbackAsync(Guid.NewGuid(), BillerPaymentOutcome.Completed);

        // Assert
        Assert.Equal(1, repo.GetCalls);
        Assert.Equal(0, repo.SaveCalls);
        Assert.Equal(0, wallet.CaptureCalls);
        Assert.Equal(0, wallet.ReleaseCalls);
        Assert.Empty(outbox.Events);
    }

    [Theory]
    [InlineData(PaymentStatus.Initiated)]
    [InlineData(PaymentStatus.FundsHeld)]
    [InlineData(PaymentStatus.Rejected)]
    [InlineData(PaymentStatus.SentToBiller)]
    [InlineData(PaymentStatus.Completed)]
    [InlineData(PaymentStatus.Failed)]
    [InlineData(PaymentStatus.Refunded)]
    public async Task HandleBillerCallbackAsync_WhenPaymentIsNotUnknown_IgnoresCallback(PaymentStatus status)
    {
        // Arrange
        var payment = CreatePaymentInStatus(status);
        var repo = new FakePaymentRepository(payment);
        var wallet = new FakeWalletPort();
        var outbox = new FakeOutboxWriter();
        var service = CreateService(repo, wallet, outbox);

        // Act
        await service.HandleBillerCallbackAsync(payment.Id, BillerPaymentOutcome.Completed, "EXT-1");

        // Assert
        Assert.Equal(status, payment.Status);
        Assert.Equal(0, repo.SaveCalls);
        Assert.Equal(0, wallet.CaptureCalls);
        Assert.Equal(0, wallet.ReleaseCalls);
        Assert.Empty(outbox.Events);
    }

    [Fact]
    public async Task HandleBillerCallbackAsync_WhenCompleted_CapturesHoldAndEnqueuesCompletedEvent()
    {
        // Arrange
        var payment = CreateUnknownPayment(amount: 50m, fee: 2.50m);
        var repo = new FakePaymentRepository(payment);
        var wallet = new FakeWalletPort();
        var outbox = new FakeOutboxWriter();
        var service = CreateService(repo, wallet, outbox);

        // Act
        await service.HandleBillerCallbackAsync(payment.Id, BillerPaymentOutcome.Completed, "EXT-777");

        // Assert
        Assert.Equal(PaymentStatus.Completed, payment.Status);
        Assert.Equal("EXT-777", payment.BillerReference);
        Assert.Null(payment.NextRetryAt);

        Assert.Equal(1, wallet.CaptureCalls);
        Assert.Equal(52.50m, wallet.LastCaptureAmount);
        Assert.Equal(0, wallet.ReleaseCalls);

        var evt = Assert.Single(outbox.Events.OfType<PaymentCompletedEvent>());
        Assert.Equal(payment.Id, evt.PaymentId);
        Assert.Equal(AccountId, evt.AccountId);
        Assert.Equal(BillerCode, evt.BillerCode);
        Assert.Equal(50m, evt.Amount);
        Assert.Equal(2.50m, evt.Fee);

        Assert.Equal(1, repo.SaveCalls);
    }

    [Fact]
    public async Task HandleBillerCallbackAsync_WhenFailed_ReleasesHoldRefundsAndEnqueuesFailedEvent()
    {
        // Arrange
        var payment = CreateUnknownPayment(amount: 50m, fee: 2.50m);
        var repo = new FakePaymentRepository(payment);
        var wallet = new FakeWalletPort();
        var outbox = new FakeOutboxWriter();
        var service = CreateService(repo, wallet, outbox);

        // Act
        await service.HandleBillerCallbackAsync(
            payment.Id,
            BillerPaymentOutcome.Failed,
            "EXT-888",
            "Operator error");

        // Assert
        Assert.Equal(PaymentStatus.Refunded, payment.Status);
        Assert.Equal("Operator error", payment.FailureReason);
        Assert.Equal("EXT-888", payment.BillerReference);
        Assert.Null(payment.NextRetryAt);

        Assert.Equal(1, wallet.ReleaseCalls);
        Assert.Equal(52.50m, wallet.LastReleaseAmount);
        Assert.Equal(0, wallet.CaptureCalls);

        var evt = Assert.Single(outbox.Events.OfType<PaymentFailedEvent>());
        Assert.Equal(payment.Id, evt.PaymentId);
        Assert.Equal(AccountId, evt.AccountId);
        Assert.Equal(BillerCode, evt.BillerCode);
        Assert.Equal(50m, evt.Amount);
        Assert.Equal("Operator error", evt.Reason);

        Assert.Equal(1, repo.SaveCalls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task HandleBillerCallbackAsync_WhenFailedWithoutReason_UsesDefaultReason(string? reason)
    {
        // Arrange
        var payment = CreateUnknownPayment();
        var repo = new FakePaymentRepository(payment);
        var wallet = new FakeWalletPort();
        var outbox = new FakeOutboxWriter();
        var service = CreateService(repo, wallet, outbox);

        // Act
        await service.HandleBillerCallbackAsync(payment.Id, BillerPaymentOutcome.Failed, null, reason);

        // Assert
        Assert.Equal("Biller reported failure.", payment.FailureReason);
        var evt = Assert.Single(outbox.Events.OfType<PaymentFailedEvent>());
        Assert.Equal("Biller reported failure.", evt.Reason);
        Assert.Equal(PaymentStatus.Refunded, payment.Status);
    }

    [Fact]
    public async Task HandleBillerCallbackAsync_WhenOutcomeIsUnknown_DoesNothing()
    {
        // Arrange
        var payment = CreateUnknownPayment();
        var repo = new FakePaymentRepository(payment);
        var wallet = new FakeWalletPort();
        var outbox = new FakeOutboxWriter();
        var service = CreateService(repo, wallet, outbox);

        // Act
        await service.HandleBillerCallbackAsync(payment.Id, BillerPaymentOutcome.Unknown, "EXT-1");

        // Assert
        Assert.Equal(PaymentStatus.Unknown, payment.Status);
        Assert.Equal(0, repo.SaveCalls);
        Assert.Equal(0, wallet.CaptureCalls);
        Assert.Equal(0, wallet.ReleaseCalls);
        Assert.Empty(outbox.Events);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task HandleBillerCallbackAsync_WhenCompletedWithoutExternalReference_DoesNotSetBillerReference(string? externalReference)
    {
        // Arrange
        var payment = CreateUnknownPayment();
        var repo = new FakePaymentRepository(payment);
        var wallet = new FakeWalletPort();
        var outbox = new FakeOutboxWriter();
        var service = CreateService(repo, wallet, outbox);

        // Act
        await service.HandleBillerCallbackAsync(payment.Id, BillerPaymentOutcome.Completed, externalReference);

        // Assert
        Assert.Equal(PaymentStatus.Completed, payment.Status);
        Assert.Null(payment.BillerReference);
        Assert.Equal(1, wallet.CaptureCalls);
        Assert.Single(outbox.Events.OfType<PaymentCompletedEvent>());
    }

    [Fact]
    public async Task HandleBillerCallbackAsync_WhenCalledTwiceForSamePayment_SecondIsIgnored()
    {
        // Arrange
        var payment = CreateUnknownPayment();
        var repo = new FakePaymentRepository(payment);
        var wallet = new FakeWalletPort();
        var outbox = new FakeOutboxWriter();
        var service = CreateService(repo, wallet, outbox);

        // Act
        await service.HandleBillerCallbackAsync(payment.Id, BillerPaymentOutcome.Completed, "EXT-777");
        await service.HandleBillerCallbackAsync(payment.Id, BillerPaymentOutcome.Completed, "EXT-777");

        // Assert
        Assert.Equal(PaymentStatus.Completed, payment.Status);
        Assert.Equal(1, wallet.CaptureCalls);
        Assert.Equal(1, repo.SaveCalls);
        Assert.Single(outbox.Events);
    }

    [Fact]
    public async Task HandleBillerCallbackAsync_WhenCompleted_EnqueuesEventBeforeSaving()
    {
        // Arrange
        var payment = CreateUnknownPayment();
        var outbox = new FakeOutboxWriter();
        int eventsAtSave = -1;
        var repo = new FakePaymentRepository(payment) { OnSave = () => eventsAtSave = outbox.Events.Count };
        var wallet = new FakeWalletPort();
        var service = CreateService(repo, wallet, outbox);

        // Act
        await service.HandleBillerCallbackAsync(payment.Id, BillerPaymentOutcome.Completed, "EXT-777");

        // Assert
        Assert.Equal(1, eventsAtSave);
        Assert.Equal(1, repo.SaveCalls);
    }

    // --- Helpers ---

    private static PaymentCallbackService CreateService(
        IPaymentRepository repo,
        IWalletService wallet,
        IOutboxWriter outbox)
        => new(repo, wallet, outbox, NullLogger<PaymentCallbackService>.Instance);

    private static Payment CreateUnknownPayment(decimal amount = 50m, decimal fee = 2.50m)
    {
        var payment = new Payment(AccountId, BillerCode, new Money(amount), "01012345678");
        payment.SetFee(new Money(fee));
        payment.MarkFundsHeld();
        payment.MarkSentToBiller();
        payment.MarkUnknown();
        return payment;
    }

    private static Payment CreatePaymentInStatus(PaymentStatus status)
    {
        var payment = new Payment(AccountId, BillerCode, new Money(50m), "01012345678");
        payment.SetFee(new Money(2.50m));

        switch (status)
        {
            case PaymentStatus.Initiated:
                break;
            case PaymentStatus.Rejected:
                payment.MarkRejected("Rejected");
                break;
            case PaymentStatus.FundsHeld:
                payment.MarkFundsHeld();
                break;
            case PaymentStatus.SentToBiller:
                payment.MarkFundsHeld();
                payment.MarkSentToBiller();
                break;
            case PaymentStatus.Completed:
                payment.MarkFundsHeld();
                payment.MarkSentToBiller();
                payment.MarkCompleted();
                break;
            case PaymentStatus.Unknown:
                payment.MarkFundsHeld();
                payment.MarkSentToBiller();
                payment.MarkUnknown();
                break;
            case PaymentStatus.Failed:
                payment.MarkFundsHeld();
                payment.MarkSentToBiller();
                payment.MarkFailed("Failed");
                break;
            case PaymentStatus.Refunded:
                payment.MarkFundsHeld();
                payment.MarkSentToBiller();
                payment.MarkFailed("Failed");
                payment.MarkRefunded();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(status));
        }

        return payment;
    }

    // --- Fakes ---

    private class FakePaymentRepository : IPaymentRepository
    {
        private readonly Dictionary<Guid, Payment> _store = new();

        public int GetCalls { get; private set; }
        public int SaveCalls { get; private set; }
        public Action? OnSave { get; set; }

        public FakePaymentRepository(params Payment[] payments)
        {
            foreach (var p in payments)
                _store[p.Id] = p;
        }

        public Task<Payment?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            GetCalls++;
            return Task.FromResult(_store.TryGetValue(id, out var payment) ? payment : null);
        }

        public Task SaveAsync(Payment payment, CancellationToken ct = default)
        {
            OnSave?.Invoke();
            SaveCalls++;
            _store[payment.Id] = payment;
            return Task.CompletedTask;
        }
    }

    private class FakeWalletPort : IWalletService
    {
        public int CaptureCalls { get; private set; }
        public int ReleaseCalls { get; private set; }
        public decimal LastCaptureAmount { get; private set; }
        public decimal LastReleaseAmount { get; private set; }

        public Task<bool> HoldFundsAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default) =>
            Task.FromResult(true);

        public Task CaptureHoldAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default)
        {
            CaptureCalls++;
            LastCaptureAmount = amount;
            return Task.CompletedTask;
        }

        public Task ReleaseHoldAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default)
        {
            ReleaseCalls++;
            LastReleaseAmount = amount;
            return Task.CompletedTask;
        }
    }

    private class FakeOutboxWriter : IOutboxWriter
    {
        public List<INotification> Events { get; } = [];

        public void Enqueue(INotification integrationEvent) => Events.Add(integrationEvent);
    }
}