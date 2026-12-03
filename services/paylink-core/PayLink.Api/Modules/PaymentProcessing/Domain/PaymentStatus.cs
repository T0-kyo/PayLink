namespace PayLink.Api.Modules.PaymentProcessing.Domain;

public enum PaymentStatus
{
    Initiated,
    FundsHeld,
    Rejected,
    SentToBiller,
    Completed,
    Failed,
    Unknown,
    Refunded
}