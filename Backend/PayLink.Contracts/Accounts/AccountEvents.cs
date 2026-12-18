using MediatR;

namespace PayLink.Contracts.Accounts;

public sealed record AccountRegisteredEvent(
    Guid AccountId, Guid WalletId, string Phone, string Name, string Role, DateTime OccurredAt) : INotification;

public sealed record AccountBlockedEvent(
    Guid AccountId, string Phone, string Reason, DateTime OccurredAt) : INotification;

public sealed record AccountUnblockedEvent(
    Guid AccountId, string Phone, DateTime OccurredAt) : INotification;
