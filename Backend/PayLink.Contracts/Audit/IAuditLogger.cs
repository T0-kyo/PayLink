namespace PayLink.Contracts.Audit;

/// <summary>Who caused the action. The audit log records this next to the actor's account id.</summary>
public static class AuditActorKinds
{
    public const string Customer = "Customer";
    public const string Agent = "Agent";
    public const string Support = "Support";
    public const string Admin = "Admin";
    public const string System = "System";
}

/// <summary>What was done. Kept as constants so the log stays queryable instead of free text.</summary>
public static class AuditActions
{
    public const string FundsHeld = "FundsHeld";
    public const string FundsReleased = "FundsReleased";
    public const string FundsCaptured = "FundsCaptured";
    public const string PaymentCompleted = "PaymentCompleted";
    public const string PaymentFailed = "PaymentFailed";
    public const string PaymentUnknown = "PaymentUnknown";
    public const string PaymentRefunded = "PaymentRefunded";
    public const string RefundRequested = "RefundRequested";
    public const string RefundApproved = "RefundApproved";
    public const string RefundRejected = "RefundRejected";
    public const string RefundCredited = "RefundCredited";
    public const string WalletToppedUp = "WalletToppedUp";
    public const string WalletTopUpFailed = "WalletTopUpFailed";
    public const string CommissionRecorded = "CommissionRecorded";
    public const string FeeRuleCreated = "FeeRuleCreated";
    public const string FeeRuleUpdated = "FeeRuleUpdated";
    public const string BillerCreated = "BillerCreated";
    public const string BillerUpdated = "BillerUpdated";
    public const string BillerActivated = "BillerActivated";
    public const string BillerDeactivated = "BillerDeactivated";
    public const string FraudLimitsUpdated = "FraudLimitsUpdated";
}

public static class AuditEntityTypes
{
    public const string Payment = "Payment";
    public const string RefundRequest = "RefundRequest";
    public const string Biller = "Biller";
    public const string Wallet = "Wallet";
    public const string TopUp = "TopUp";
    public const string Commission = "Commission";
    public const string FeeRule = "FeeRule";
    public const string FraudSettings = "FraudSettings";
}

/// <summary>
/// One thing that happened: what (<paramref name="Action"/>), to what (<paramref name="EntityType"/> +
/// <paramref name="EntityId"/>), by whom (<paramref name="ActorAccountId"/> + <paramref name="ActorKind"/>)
/// and why (<paramref name="Reason"/>), with optional JSON details for amounts.
/// </summary>
public record AuditRecord(
    string Action,
    string EntityType,
    Guid? EntityId,
    string? Reason = null,
    Guid? ActorAccountId = null,
    string ActorKind = AuditActorKinds.System,
    string? Details = null);

/// <summary>
/// Port implemented by the Audit module. Calling it only ADDS an entry to the current unit of work;
/// the top-level handler saves it with the business change, so the log and the change are atomic.
/// </summary>
public interface IAuditLogger
{
    void Record(AuditRecord record);
}
