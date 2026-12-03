namespace PayLink.Api.Modules.PaymentProcessing.Domain.Fraud;

public class VelocityHandler(int maxPaymentsPerMinute) : FraudCheckHandlerBase
{
    protected override FraudCheckResult Check(FraudCheckContext context) =>
        context.PaymentsInLastMinute > maxPaymentsPerMinute
            ? FraudCheckResult.Reject($"Velocity limit exceeded: max {maxPaymentsPerMinute} payments per minute.")
            : FraudCheckResult.Allow();
}