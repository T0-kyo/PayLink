using MediatR;
using PayLink.Contracts.Idempotency;
using PayLink.Shared.ValueObjects;

namespace PayLink.FeesCommissions.Application.Commands.RecordCommission;

/// <summary>
/// Sent by <c>PaymentCompletedEventHandler</c>. Money moves (agent wallet credit), so it is idempotent:
/// one commission per payment, however many times the event is delivered.
/// </summary>
public sealed record RecordCommissionCommand(Guid PaymentId, Guid AgentId, Guid AgentWalletId, Money ServiceFee)
    : IRequest, IIdempotentCommand
{
    public string IdempotencyKey => $"commission:{PaymentId}";
}
