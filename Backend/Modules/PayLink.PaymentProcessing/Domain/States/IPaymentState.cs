using PayLink.Shared.Exceptions;

namespace PayLink.PaymentProcessing.Domain.States;

public interface IPaymentState
{
    PaymentStatus Status { get; }
    IPaymentState MarkFundsHeld();
    IPaymentState MarkRejected(string reason);
    IPaymentState MarkSentToBiller();
    IPaymentState MarkCompleted();
    IPaymentState MarkFailed(string reason);
    IPaymentState MarkUnknown();
    IPaymentState MarkRefunded();
}

public abstract class PaymentStateBase : IPaymentState
{
    public abstract PaymentStatus Status { get; }

    public virtual IPaymentState MarkFundsHeld() => Invalid(nameof(MarkFundsHeld));
    public virtual IPaymentState MarkRejected(string reason) => Invalid(nameof(MarkRejected));
    public virtual IPaymentState MarkSentToBiller() => Invalid(nameof(MarkSentToBiller));
    public virtual IPaymentState MarkCompleted() => Invalid(nameof(MarkCompleted));
    public virtual IPaymentState MarkFailed(string reason) => Invalid(nameof(MarkFailed));
    public virtual IPaymentState MarkUnknown() => Invalid(nameof(MarkUnknown));
    public virtual IPaymentState MarkRefunded() => Invalid(nameof(MarkRefunded));

    private IPaymentState Invalid(string action) =>
        throw new ConflictException($"Cannot execute '{action}' while payment is in '{Status}' state.");
}