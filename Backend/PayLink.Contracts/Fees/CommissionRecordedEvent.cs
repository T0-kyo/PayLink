using MediatR;
using PayLink.Shared.ValueObjects;

namespace PayLink.Contracts.Fees;

/// <summary>An agent commission was recorded and credited to the agent's wallet.</summary>
public sealed record CommissionRecordedEvent(
    Guid PaymentId, Guid AgentId, Guid AgentWalletId, Money CommissionAmount, DateTime OccurredAt) : INotification;
