namespace PayLink.Contracts.Reconciliation;

/// <summary>
/// A payment as Reconciliation is allowed to see it.
/// Reconciliation does not own the PAYMENTS table, so PaymentProcessing exposes this projection instead.
/// The values are intentionally identical to the payment module's own status names.
/// </summary>
public enum PaymentRecordStatus
{
    Initiated,
    FundsHeld,
    Rejected,
    SentToBiller,
    Completed,
    Failed,
    Unknown,
    Refunded
}

public record PaymentRecord(
    Guid PaymentId,
    Guid AccountId,
    string BillerCode,
    decimal Amount,
    decimal Fee,
    PaymentRecordStatus Status,
    string? BillerReference,
    DateTime CreatedAt);

/// <summary>Port implemented by Payment Processing so Reconciliation can compare without owning its tables.</summary>
public interface IPaymentReconciliationReader
{
    Task<IReadOnlyList<PaymentRecord>> GetPaymentsInWindowAsync(
        string billerCode,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken ct = default);

    Task<PaymentRecord?> GetByIdAsync(Guid paymentId, CancellationToken ct = default);
}
