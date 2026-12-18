using PayLink.Shared.Entities;
using PayLink.Shared.ValueObjects;

namespace PayLink.Reconciliation.Domain;

/// <summary>One line of the biller's file, normalized by the Biller Integration parser.</summary>
public class SettlementLine : BaseEntity
{
    public Guid SettlementFileId { get; private set; }
    public string Reference { get; private set; } = string.Empty;

    /// <summary>Null when the biller's file carries no amount (NetCo).</summary>
    public Money? Amount { get; private set; }

    public bool IsPaid { get; private set; }
    public Guid? MatchedPaymentId { get; private set; }

    private SettlementLine() { } // EF Core

    public SettlementLine(Guid settlementFileId, string reference, Money? amount, bool isPaid, Guid? matchedPaymentId)
    {
        SettlementFileId = settlementFileId;
        Reference = reference;
        Amount = amount;
        IsPaid = isPaid;
        MatchedPaymentId = matchedPaymentId;
    }
}
