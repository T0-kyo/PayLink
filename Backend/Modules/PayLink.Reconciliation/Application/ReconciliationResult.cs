using PayLink.Reconciliation.Domain;

namespace PayLink.Reconciliation.Application;

/// <summary>What one reconciliation run produced. Returned by the manual endpoint and used by the nightly worker.</summary>
public sealed record ReconciliationRunResult(
    string BillerCode,
    DateOnly BusinessDate,
    SettlementFileStatus Status,
    int LineCount,
    int MatchedCount,
    int FinalizedCompletedCount,
    int FinalizedFailedCount,
    int RefundedCount,
    int DiscrepancyCount,
    bool AlreadyReconciled,
    string? Error)
{
    public static ReconciliationRunResult AlreadyDone(
        string billerCode,
        DateOnly businessDate,
        int lineCount,
        int matchedCount,
        int finalizedCompletedCount,
        int finalizedFailedCount,
        int refundedCount,
        int discrepancyCount) =>
        new(billerCode, businessDate, SettlementFileStatus.Reconciled, lineCount,
            matchedCount, finalizedCompletedCount, finalizedFailedCount, refundedCount,
            discrepancyCount, AlreadyReconciled: true, Error: null);
}
