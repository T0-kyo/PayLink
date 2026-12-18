namespace PayLink.Reconciliation.Domain;

public enum SettlementFileStatus
{
    /// <summary>Fetched and compared.</summary>
    Reconciled,

    /// <summary>The biller's file could not be fetched or parsed; nothing was compared.</summary>
    Failed
}
