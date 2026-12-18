using PayLink.PaymentProcessing.Domain;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;

namespace PayLink.Tests.PaymentProcessing;

public class PaymentStateMachinetests
{
    [Fact]
    public void NewPayment_ShouldStartInInitiatedState()
    {
        var payment = new Payment(Guid.NewGuid(), Guid.NewGuid(), "ELECTRO_CO", new Money(350.00m), "CUST-001");
        Assert.Equal(PaymentStatus.Initiated, payment.Status);
    }

    [Theory]
    [InlineData(PaymentStatus.FundsHeld)]
    [InlineData(PaymentStatus.Rejected)]
    public void Initiated_ShouldAllowValidTransitions(PaymentStatus to)
    {
        var payment = new Payment(Guid.NewGuid(), Guid.NewGuid(), "ELECTRO_CO", new Money(350.00m), "CUST-001");
        if (to == PaymentStatus.FundsHeld) payment.MarkFundsHeld();
        else payment.MarkRejected("Insufficient funds");

        Assert.Equal(to, payment.Status);
    }

    [Fact]
    public void FullHappyPath_ShouldReachCompleted()
    {
        var payment = new Payment(Guid.NewGuid(), Guid.NewGuid(), "ELECTRO_CO", new Money(350.00m), "CUST-001");
        payment.MarkFundsHeld();
        payment.MarkSentToBiller();
        payment.MarkCompleted();

        Assert.Equal(PaymentStatus.Completed, payment.Status);
    }

    [Fact]
    public void TimeoutThenFailure_ShouldAllowRefund()
    {
        var payment = new Payment(Guid.NewGuid(), Guid.NewGuid(), "ELECTRO_CO", new Money(350.00m), "CUST-001");
        payment.MarkFundsHeld();
        payment.MarkSentToBiller();
        payment.MarkUnknown();
        payment.MarkFailed("Biller confirmed failure");
        payment.MarkRefunded();

        Assert.Equal(PaymentStatus.Refunded, payment.Status);
    }

    [Fact]
    public void UnknownPayment_CannotBeRefundedDirectly()
    {
        var payment = new Payment(Guid.NewGuid(), Guid.NewGuid(), "ELECTRO_CO", new Money(350.00m), "CUST-001");
        payment.MarkFundsHeld();
        payment.MarkSentToBiller();
        payment.MarkUnknown();

        Assert.Throws<InvalidOperationException>(() => payment.MarkRefunded());
    }

    [Fact]
    public void CompletedPayment_CannotTransitionToFailed()
    {
        var payment = new Payment(Guid.NewGuid(), Guid.NewGuid(), "ELECTRO_CO", new Money(350.00m), "CUST-001");
        payment.MarkFundsHeld();
        payment.MarkSentToBiller();
        payment.MarkCompleted();

        Assert.Throws<InvalidOperationException>(() => payment.MarkFailed("Late error"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void NewPayment_WithInvalidBillerCode_ShouldThrowArgumentException(string invalidBillerCode)
    {
        Assert.Throws<ArgumentException>(() =>
            new Payment(Guid.NewGuid(), invalidBillerCode, new Money(350.00m), "CUST-001"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-50)]
    public void NewPayment_WithNonPositiveAmount_ShouldThrowDomainException(decimal invalidAmount)
    {
        Assert.Throws<DomainException>(() =>
            new Payment(Guid.NewGuid(), "ELECTRO_CO", new Money(invalidAmount), "CUST-001"));
    }

    [Fact]
    public void UnknownRetry_FollowsTheOneFiveFifteenMinuteSchedule()
    {
        var payment = new Payment(Guid.NewGuid(), Guid.NewGuid(), "ELECTRO_CO", new Money(350.00m), "CUST-001");
        payment.MarkFundsHeld();
        payment.MarkSentToBiller();

        var unknownAt = DateTime.UtcNow;
        payment.MarkUnknown();
        var first = payment.NextRetryAt!.Value;

        payment.RecordUnknownRetry();
        var second = payment.NextRetryAt!.Value;

        payment.RecordUnknownRetry();
        var third = payment.NextRetryAt!.Value;

        payment.RecordUnknownRetry();
        var afterLastRetry = payment.NextRetryAt;

        // FR-13: re-query at 1, 5 and 15 minutes after the payment went Unknown - measured from the
        // moment it went Unknown, not from the previous retry (which compounded to 1, 6 and 21).
        Assert.InRange((first - unknownAt).TotalMinutes, 0.9, 1.1);
        Assert.InRange((second - unknownAt).TotalMinutes, 4.9, 5.1);
        Assert.InRange((third - unknownAt).TotalMinutes, 14.9, 15.1);
        Assert.Null(afterLastRetry);
        Assert.Equal(3, payment.RetryCount);
    }

    [Fact]
    public void UnknownRetry_LateRetryDoesNotStretchTheSchedule()
    {
        var payment = new Payment(Guid.NewGuid(), Guid.NewGuid(), "ELECTRO_CO", new Money(350.00m), "CUST-001");
        payment.MarkFundsHeld();
        payment.MarkSentToBiller();

        var unknownAt = DateTime.UtcNow;
        payment.MarkUnknown();

        // The poller runs late; the next slot is still measured from the due time, not from now.
        Thread.Sleep(50);
        payment.RecordUnknownRetry();

        Assert.InRange((payment.NextRetryAt!.Value - unknownAt).TotalMinutes, 4.9, 5.1);
    }
}