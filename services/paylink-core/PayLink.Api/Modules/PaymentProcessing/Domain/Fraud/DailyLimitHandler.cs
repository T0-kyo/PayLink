namespace PayLink.Api.Modules.PaymentProcessing.Domain.Fraud;

public class DailyLimitHandler(decimal basicLimit, decimal verifiedLimit) : FraudCheckHandlerBase
{
    protected override FraudCheckResult Check(FraudCheckContext context)
    {
        var limit = context.IsVerified ? verifiedLimit : basicLimit;
        return context.SpentToday + context.PaymentAmount > limit
            ? FraudCheckResult.Reject($"Daily limit of {limit} EGP exceeded.")
            : FraudCheckResult.Allow();
    }
}