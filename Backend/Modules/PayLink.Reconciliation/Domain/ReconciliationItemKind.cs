namespace PayLink.Reconciliation.Domain;

/// <summary>Why a settlement line ended up in the reconciliation report.</summary>
public enum ReconciliationItemKind
{
    /// <summary>PayLink and the biller agree.</summary>
    Matched,

    /// <summary>Unknown payment the biller now confirms: finalized to Completed.</summary>
    FinalizedCompleted,

    /// <summary>Unknown payment the biller says it refused: finalized to Failed and refunded.</summary>
    FinalizedFailed,

    /// <summary>Unknown payment the settlement file never mentions: Failed and refunded.</summary>
    RefundedNotInSettlement,

    /// <summary>PayLink's final status and the biller's file disagree (hard case 7).</summary>
    StatusMismatch,

    /// <summary>The biller's amount differs from the amount PayLink charged.</summary>
    AmountMismatch,

    /// <summary>The file lists a reference PayLink has no payment for.</summary>
    UnknownReference,

    /// <summary>PayLink has the payment as Completed but the file does not list it.</summary>
    CompletedNotInSettlement
}

public static class ReconciliationItemKindExtensions
{
    /// <summary>True when a human has to look at it. Matched and finalized rows need no review.</summary>
    public static bool IsDiscrepancy(this ReconciliationItemKind kind) => kind is
        ReconciliationItemKind.StatusMismatch or
        ReconciliationItemKind.AmountMismatch or
        ReconciliationItemKind.UnknownReference or
        ReconciliationItemKind.CompletedNotInSettlement;
}
