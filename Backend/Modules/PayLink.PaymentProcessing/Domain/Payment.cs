using PayLink.PaymentProcessing.Domain.States;
using PayLink.Shared.Entities;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;

namespace PayLink.PaymentProcessing.Domain;

public class Payment : BaseEntity
{
    /// <summary>FR-13: minutes after the payment went Unknown at which the status is re-queried.</summary>
    private static readonly int[] RetryScheduleMinutes = [1, 5, 15];

    private IPaymentState? _state;

    public Guid AccountId { get; private set; }
    public string BillerCode { get; private set; } = string.Empty;
    public string CustomerReference { get; private set; } = string.Empty;
    public Money Amount { get; private set; } = new(0m);
    public Money Fee { get; private set; } = new(0m);
    public string? BillerReference { get; private set; }
    public PaymentStatus Status { get; private set; }
    public string? FailureReason { get; private set; }
    public int RetryCount { get; private set; }
    public DateTime? NextRetryAt { get; private set; }

    private IPaymentState CurrentState => _state ??= ResolveState(Status);

    // Required by EF Core when loading rows from PostgreSQL
    private Payment() { }

    public Payment(Guid accountId, string billerCode, Money amount, string customerReference)
    {
        if (string.IsNullOrWhiteSpace(billerCode))
            throw new ArgumentException("Biller code is required.", nameof(billerCode));
        if (string.IsNullOrWhiteSpace(customerReference))
            throw new DomainException("Customer reference is required.");
        if (amount is null || amount.Amount <= 0)
            throw new DomainException("Amount must be greater than zero.");

        AccountId = accountId;
        BillerCode = billerCode;
        CustomerReference = customerReference;
        Amount = amount;
        Status = PaymentStatus.Initiated;
        _state = new InitiatedState();
    }

    public Payment(Guid id, Guid accountId, string billerCode, Money amount, string customerReference)
        : this(accountId, billerCode, amount, customerReference)
    {
        Id = id;
    }

    public void SetFee(Money fee)
    {
        Fee = fee;
        MarkAsUpdated();
    }

    public void SetBillerReference(string? billerReference)
    {
        if (string.IsNullOrWhiteSpace(billerReference))
            return;

        BillerReference = billerReference.Trim();
        MarkAsUpdated();
    }

    public void MarkFundsHeld() => TransitionTo(CurrentState.MarkFundsHeld());

    public void MarkRejected(string reason)
    {
        TransitionTo(CurrentState.MarkRejected(reason));
        FailureReason = reason;
    }

    public void MarkSentToBiller() => TransitionTo(CurrentState.MarkSentToBiller());
    public void MarkCompleted()
    {
        TransitionTo(CurrentState.MarkCompleted());
        NextRetryAt = null;
    }

    public void MarkFailed(string reason)
    {
        TransitionTo(CurrentState.MarkFailed(reason));
        FailureReason = reason;
        NextRetryAt = null;
    }

    public void MarkUnknown()
    {
        TransitionTo(CurrentState.MarkUnknown());
        RetryCount = 0;
        NextRetryAt = DateTime.UtcNow.AddMinutes(RetryScheduleMinutes[0]);
    }

    public void RecordUnknownRetry()
    {
        RetryCount++;

        // FR-13: status re-queries at 1, 5 and 15 minutes after the payment went Unknown. Each next
        // slot is measured from the previous due time, not from when the retry happened, so a slow
        // poll cannot stretch the schedule.
        NextRetryAt = RetryCount < RetryScheduleMinutes.Length
            ? (NextRetryAt ?? DateTime.UtcNow).AddMinutes(RetryScheduleMinutes[RetryCount] - RetryScheduleMinutes[RetryCount - 1])
            : null; // Max retries (1m, 5m, 15m) reached

        MarkAsUpdated();
    }

    public void MarkRefunded() => TransitionTo(CurrentState.MarkRefunded());

    private void TransitionTo(IPaymentState nextState)
    {
        _state = nextState;
        Status = nextState.Status;
        MarkAsUpdated();
    }

    private static IPaymentState ResolveState(PaymentStatus status) => status switch
    {
        PaymentStatus.Initiated => new InitiatedState(),
        PaymentStatus.FundsHeld => new FundsHeldState(),
        PaymentStatus.Rejected => new RejectedState(),
        PaymentStatus.SentToBiller => new SentToBillerState(),
        PaymentStatus.Completed => new CompletedState(),
        PaymentStatus.Failed => new FailedState(),
        PaymentStatus.Unknown => new UnknownState(),
        PaymentStatus.Refunded => new RefundedState(),
        _ => throw new InvalidOperationException($"Unknown payment status: {status}")
    };
}