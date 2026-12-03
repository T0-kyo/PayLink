using PayLink.Api.Modules.PaymentProcessing.Domain.States;

namespace PayLink.Api.Modules.PaymentProcessing.Domain;

public class Payment
{
    private IPaymentState _state;

    public Guid Id { get; }
    public Guid AccountId { get; }
    public string BillerCode { get; }
    public decimal Amount { get; }
    public string? FailureReason { get; private set; }
    public PaymentStatus Status => _state.Status;

    public Payment(Guid accountId, string billerCode, decimal amount)
    {
        if (string.IsNullOrWhiteSpace(billerCode))
            throw new ArgumentException("Biller code is required.", nameof(billerCode));
        if (amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be greater than zero.");

        Id = Guid.NewGuid();
        AccountId = accountId;
        BillerCode = billerCode;
        Amount = amount;
        _state = new InitiatedState();
    }

    public Payment(Guid id, Guid accountId, string billerCode, decimal amount)
        : this(accountId, billerCode, amount)
    {
        Id = id;
    }

    public void MarkFundsHeld() => _state = _state.MarkFundsHeld();

    public void MarkRejected(string reason)
    {
        _state = _state.MarkRejected(reason);
        FailureReason = reason;
    }

    public void MarkSentToBiller() => _state = _state.MarkSentToBiller();
    public void MarkCompleted() => _state = _state.MarkCompleted();

    public void MarkFailed(string reason)
    {
        _state = _state.MarkFailed(reason);
        FailureReason = reason;
    }

    public void MarkUnknown() => _state = _state.MarkUnknown();
    public void MarkRefunded() => _state = _state.MarkRefunded();
}