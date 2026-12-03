using PayLink.Api.Modules.PaymentProcessing.Domain.Fraud;

namespace PayLink.Tests.PaymentProcessing;

public class FraudChainTests
{
    private static IFraudCheckHandler BuildChain()
    {
        var blocked = new AccountBlockedHandler();
        var velocity = new VelocityHandler(maxPaymentsPerMinute: 5);
        var dailyLimit = new DailyLimitHandler(basicLimit: 5000m, verifiedLimit: 30000m);

        blocked.SetNext(velocity).SetNext(dailyLimit);
        return blocked;
    }

    [Fact]
    public void BlockedAccount_ShouldBeRejectedImmediately()
    {
        var chain = BuildChain();
        var context = new FraudCheckContext(
            IsAccountBlocked: true,
            IsVerified: false,
            PaymentsInLastMinute: 0,
            SpentToday: 0m,
            PaymentAmount: 100m);

        var result = chain.Handle(context);

        Assert.False(result.IsAllowed);
        Assert.Contains("blocked", result.Reason!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void VelocityExceeded_ShouldBeRejected()
    {
        var chain = BuildChain();
        var context = new FraudCheckContext(
            IsAccountBlocked: false,
            IsVerified: true,
            PaymentsInLastMinute: 6,
            SpentToday: 0m,
            PaymentAmount: 100m);

        var result = chain.Handle(context);

        Assert.False(result.IsAllowed);
        Assert.Contains("velocity", result.Reason!, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(false, 4800, 200, true)]   // Basic: 5000 <= 5000 -> Pass
    [InlineData(false, 4800, 201, false)]  // Basic: 5001 > 5000 -> Reject
    [InlineData(true, 25000, 5000, true)]  // Verified: 30000 <= 30000 -> Pass
    [InlineData(true, 25000, 5001, false)] // Verified: 30001 > 30000 -> Reject
    public void DailyLimit_ShouldEnforceTierLimits(
        bool isVerified, decimal spentToday, decimal amount, bool expectedAllowed)
    {
        var chain = BuildChain();
        var context = new FraudCheckContext(
            IsAccountBlocked: false,
            IsVerified: isVerified,
            PaymentsInLastMinute: 1,
            SpentToday: spentToday,
            PaymentAmount: amount);

        var result = chain.Handle(context);

        Assert.Equal(expectedAllowed, result.IsAllowed);
    }
}