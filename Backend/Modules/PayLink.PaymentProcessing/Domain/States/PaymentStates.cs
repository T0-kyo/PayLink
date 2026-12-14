namespace PayLink.PaymentProcessing.Domain.States;

public sealed class InitiatedState : PaymentStateBase
{
    public override PaymentStatus Status => PaymentStatus.Initiated;
    public override IPaymentState MarkFundsHeld() => new FundsHeldState();
    public override IPaymentState MarkRejected(string reason) => new RejectedState();
}

public sealed class FundsHeldState : PaymentStateBase
{
    public override PaymentStatus Status => PaymentStatus.FundsHeld;
    public override IPaymentState MarkSentToBiller() => new SentToBillerState();
}

public sealed class SentToBillerState : PaymentStateBase
{
    public override PaymentStatus Status => PaymentStatus.SentToBiller;
    public override IPaymentState MarkCompleted() => new CompletedState();
    public override IPaymentState MarkFailed(string reason) => new FailedState();
    public override IPaymentState MarkUnknown() => new UnknownState();
}

public sealed class UnknownState : PaymentStateBase
{
    public override PaymentStatus Status => PaymentStatus.Unknown;
    public override IPaymentState MarkCompleted() => new CompletedState();
    public override IPaymentState MarkFailed(string reason) => new FailedState();
    // MarkRefunded() intentionally omitted -> throws InvalidOperationException
}

public sealed class FailedState : PaymentStateBase
{
    public override PaymentStatus Status => PaymentStatus.Failed;
    public override IPaymentState MarkRefunded() => new RefundedState();
}

public sealed class CompletedState : PaymentStateBase
{
    public override PaymentStatus Status => PaymentStatus.Completed;
    public override IPaymentState MarkRefunded() => new RefundedState();
}

public sealed class RejectedState : PaymentStateBase
{
    public override PaymentStatus Status => PaymentStatus.Rejected;
}

public sealed class RefundedState : PaymentStateBase
{
    public override PaymentStatus Status => PaymentStatus.Refunded;
}