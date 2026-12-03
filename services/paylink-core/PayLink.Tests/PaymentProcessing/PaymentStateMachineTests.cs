using PayLink.Api.Modules.PaymentProcessing.Domain;

namespace PayLink.Tests.PaymentProcessing;

public class PaymentStateMachinetests
{
    [Fact]
    public void NewPayment_ShouldStartInInitiatedState()
    {
        var payment = new Payment(Guid.NewGuid(), Guid.NewGuid(), "ELECTRO_CO", 350.00m);
        Assert.Equal(PaymentStatus.Initiated, payment.Status);
    }

    [Theory]
    [InlineData(PaymentStatus.FundsHeld)]
    [InlineData(PaymentStatus.Rejected)]
    public void Initiated_ShouldAllowValidTransitions(PaymentStatus to)
    {
        var payment = new Payment(Guid.NewGuid(), Guid.NewGuid(), "ELECTRO_CO", 350.00m);
        if (to == PaymentStatus.FundsHeld) payment.MarkFundsHeld();
        else payment.MarkRejected("Insufficient funds");

        Assert.Equal(to, payment.Status);
    }

    [Fact]
    public void FullHappyPath_ShouldReachCompleted()
    {
        var payment = new Payment(Guid.NewGuid(), Guid.NewGuid(), "ELECTRO_CO", 350.00m);
        payment.MarkFundsHeld();
        payment.MarkSentToBiller();
        payment.MarkCompleted();

        Assert.Equal(PaymentStatus.Completed, payment.Status);
    }

    [Fact]
    public void TimeoutThenFailure_ShouldAllowRefund()
    {
        var payment = new Payment(Guid.NewGuid(), Guid.NewGuid(), "ELECTRO_CO", 350.00m);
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
        var payment = new Payment(Guid.NewGuid(), Guid.NewGuid(), "ELECTRO_CO", 350.00m);
        payment.MarkFundsHeld();
        payment.MarkSentToBiller();
        payment.MarkUnknown();

        Assert.Throws<InvalidOperationException>(() => payment.MarkRefunded());
    }

    [Fact]
    public void CompletedPayment_CannotTransitionToFailed()
    {
        var payment = new Payment(Guid.NewGuid(), Guid.NewGuid(), "ELECTRO_CO", 350.00m);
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
            new Payment(Guid.NewGuid(), invalidBillerCode, 350.00m));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-50.00)]
    public void NewPayment_WithNonPositiveAmount_ShouldThrowArgumentOutOfRangeException(decimal invalidAmount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Payment(Guid.NewGuid(), "ELECTRO_CO", invalidAmount));
    }
}