namespace PayLink.Api.Modules.PaymentProcessing.Domain;

public class Payment
{
    public Guid Id { get; } = Guid.NewGuid();
    public Guid AccountId { get; }
    public string BillerCode { get; }
    public decimal Amount { get; }
    public PaymentStatus Status { get; private set; }
    public string? FailureReason { get; private set; }

    public Payment(Guid accountId, string billerCode, decimal amount)
    {
        AccountId = accountId;
        BillerCode = billerCode;
        Amount = amount;
        Status = PaymentStatus.Initiated;
    }

    public Payment(Guid id, Guid accountId, string billerCode, decimal amount)
        : this(accountId, billerCode, amount)
    {
        Id = id;
    }

    public void MarkFundsHeld()
    {
        EnsureState(PaymentStatus.Initiated);
        Status = PaymentStatus.FundsHeld;
    }

    public void MarkRejected(string reason)
    {
        EnsureState(PaymentStatus.Initiated);
        FailureReason = reason;
        Status = PaymentStatus.Rejected;
    }

    public void MarkSentToBiller()
    {
        EnsureState(PaymentStatus.FundsHeld);
        Status = PaymentStatus.SentToBiller;
    }

    public void MarkCompleted()
    {
        if (Status is not (PaymentStatus.SentToBiller or PaymentStatus.Unknown))
            throw new InvalidOperationException($"Cannot transition from {Status} to Completed.");
        Status = PaymentStatus.Completed;
    }

    public void MarkFailed(string reason)
    {
        if (Status is not (PaymentStatus.SentToBiller or PaymentStatus.Unknown))
            throw new InvalidOperationException($"Cannot transition from {Status} to Failed.");
        FailureReason = reason;
        Status = PaymentStatus.Failed;
    }

    public void MarkUnknown()
    {
        EnsureState(PaymentStatus.SentToBiller);
        Status = PaymentStatus.Unknown;
    }

    public void MarkRefunded()
    {
        EnsureState(PaymentStatus.Failed);
        Status = PaymentStatus.Refunded;
    }

    private void EnsureState(PaymentStatus expected)
    {
        if (Status != expected)
            throw new InvalidOperationException($"Invalid transition from {Status}; expected {expected}.");
    }
}