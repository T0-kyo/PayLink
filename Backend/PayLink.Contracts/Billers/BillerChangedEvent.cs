using MediatR;


namespace PayLink.Contracts.Billers;

public record BillerChangedEvent(
    string Action,
    Guid BillerId,
    string BillerCode,
    DateTimeOffset OccurredAt,
    Guid? ActorAccountId = null) : INotification;