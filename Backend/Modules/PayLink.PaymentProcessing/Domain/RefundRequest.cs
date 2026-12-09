using PayLink.Shared.Entities;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;

namespace PayLink.PaymentProcessing.Domain;

public enum RefundStatus
{
    Pending,
    Approved,
    Rejected
}

public class RefundRequest : BaseEntity
{
    public Guid PaymentId { get; private set; }
    public Guid AccountId { get; private set; }
    public Money Amount { get; private set; } = new(0m);
    public string Reason { get; private set; } = string.Empty;
    public RefundStatus Status { get; private set; }
    public string? ReviewerNotes { get; private set; }
    public DateTime? ReviewedAt { get; private set; }

    // Required by EF Core
    private RefundRequest() { }

    public RefundRequest(Guid paymentId, Guid accountId, Money amount, string reason)
    {
        if (paymentId == Guid.Empty)
            throw new DomainException("Payment ID is required.");
        if (accountId == Guid.Empty)
            throw new DomainException("Account ID is required.");
        if (amount is null || amount.Amount <= 0)
            throw new DomainException("Refund amount must be greater than zero.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("Refund reason is required.");

        PaymentId = paymentId;
        AccountId = accountId;
        Amount = amount;
        Reason = reason.Trim();
        Status = RefundStatus.Pending;
    }

    public void Approve(string? notes = null)
    {
        if (Status != RefundStatus.Pending)
            throw new DomainException($"Cannot approve a refund request in '{Status}' status.");

        Status = RefundStatus.Approved;
        ReviewerNotes = notes?.Trim();
        ReviewedAt = DateTime.UtcNow;
        MarkAsUpdated();
    }

    public void Reject(string reason)
    {
        if (Status != RefundStatus.Pending)
            throw new DomainException($"Cannot reject a refund request in '{Status}' status.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("Rejection reason is required.");

        Status = RefundStatus.Rejected;
        ReviewerNotes = reason.Trim();
        ReviewedAt = DateTime.UtcNow;
        MarkAsUpdated();
    }
}