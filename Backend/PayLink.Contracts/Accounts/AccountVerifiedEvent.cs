using MediatR;

namespace PayLink.Contracts.Accounts;

/// <summary>FR-2 / FR-25: published through the outbox when an account is upgraded to Verified.</summary>
public sealed record AccountVerifiedEvent(Guid AccountId, string Phone, DateTime OccurredAt) : INotification;
