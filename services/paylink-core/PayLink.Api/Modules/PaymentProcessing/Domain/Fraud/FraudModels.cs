namespace PayLink.Api.Modules.PaymentProcessing.Domain.Fraud;

public record FraudCheckContext(
    bool IsAccountBlocked,
    bool IsVerified,
    int PaymentsInLastMinute,
    decimal SpentToday,
    decimal PaymentAmount);

public record FraudCheckResult(bool IsAllowed, string? Reason = null)
{
    public static FraudCheckResult Allow() => new(true);
    public static FraudCheckResult Reject(string reason) => new(false, reason);
}