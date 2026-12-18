using PayLink.Shared.Entities;
using PayLink.Shared.ValueObjects;

namespace PayLink.Reconciliation.Domain;

/// <summary>
/// One outcome of the comparison: either an agreement or something support has to look at.
/// A discrepancy item never changes a payment by itself.
/// </summary>
public class ReconciliationItem : BaseEntity
{
    public Guid SettlementFileId { get; private set; }
    public Guid? PaymentId { get; private set; }
    public string Reference { get; private set; } = string.Empty;
    public ReconciliationItemKind Kind { get; private set; }
    public bool IsDiscrepancy { get; private set; }
    public string Detail { get; private set; } = string.Empty;
    public Money? Amount { get; private set; }

    private ReconciliationItem() { } // EF Core

    public ReconciliationItem(
        Guid settlementFileId,
        Guid? paymentId,
        string reference,
        ReconciliationItemKind kind,
        string detail,
        Money? amount)
    {
        SettlementFileId = settlementFileId;
        PaymentId = paymentId;
        Reference = reference;
        Kind = kind;
        IsDiscrepancy = kind.IsDiscrepancy();
        Detail = detail;
        Amount = amount;
    }
}
