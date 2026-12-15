using MediatR;
using PayLink.Contracts.Payments;
using PayLink.FeesCommissions.Application.Commands.RecordCommission;

namespace PayLink.FeesCommissions.Application.EventHandlers;

/// <summary>
/// OBSERVER side of the Outbox flow: reacts to "payment completed" without Payment Processing knowing
/// this module exists. Only payments made at an agent's terminal earn a commission (FR-17); everything
/// else is ignored. The work (and the single SaveChangesAsync) is done by <see cref="RecordCommissionCommand"/>.
/// </summary>
internal sealed class PaymentCompletedEventHandler(ISender sender) : INotificationHandler<PaymentCompletedEvent>
{
    public async Task Handle(PaymentCompletedEvent notification, CancellationToken ct)
    {
        if (notification.AgentId is null || notification.AgentWalletId is null)
            return;

        await sender.Send(
            new RecordCommissionCommand(
                notification.PaymentId,
                notification.AgentId.Value,
                notification.AgentWalletId.Value,
                notification.ServiceFee),
            ct);
    }
}
