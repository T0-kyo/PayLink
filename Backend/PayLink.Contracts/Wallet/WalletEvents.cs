using MediatR;
using PayLink.Shared.ValueObjects;

namespace PayLink.Contracts.Wallet;

/// <summary>A top-up completed and the wallet was credited (Notifications sends the SMS / push).</summary>
public sealed record WalletToppedUpEvent(
    Guid TopUpId, Guid WalletId, Guid AccountId, string Phone, Money Amount, DateTime OccurredAt) : INotification;

/// <summary>A top-up was declined; nothing was credited.</summary>
public sealed record TopUpFailedEvent(
    Guid TopUpId, Guid WalletId, Guid AccountId, string Phone, Money Amount, string Reason, DateTime OccurredAt) : INotification;
