namespace PayLink.Api.Modules.PaymentProcessing.Domain.Fraud;

public class AccountBlockedHandler : FraudCheckHandlerBase
{
    protected override FraudCheckResult Check(FraudCheckContext context) =>
        context.IsAccountBlocked
            ? FraudCheckResult.Reject("Account is blocked.")
            : FraudCheckResult.Allow();
}