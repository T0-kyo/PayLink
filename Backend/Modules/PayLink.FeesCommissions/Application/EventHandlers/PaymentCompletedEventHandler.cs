using MediatR;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Payments;
using PayLink.Contracts.Security;
using PayLink.FeesCommissions.Application.Commands.RecordCommission;
using PayLink.Shared.ValueObjects;

namespace PayLink.FeesCommissions.Application.EventHandlers;

/// <summary>
/// OBSERVER side of the Outbox flow: reacts to "payment completed" without Payment Processing knowing
/// this module exists. Only payments made from an agent's account earn a commission (FR-17, Decision #3);
/// everything else is ignored. The work (and the single SaveChangesAsync) is done by <see cref="RecordCommissionCommand"/>.
/// </summary>
internal sealed class PaymentCompletedEventHandler(
    IAccountLookupService accounts,
    ISender sender) : INotificationHandler<PaymentCompletedEvent>
{
    public async Task Handle(PaymentCompletedEvent notification, CancellationToken ct)
    {
        var account = await accounts.GetByIdAsync(notification.AccountId, ct);
        if (account is null || !string.Equals(account.Role, PayLinkRoles.Agent, StringComparison.Ordinal))
            return;

        await sender.Send(
            new RecordCommissionCommand(
                notification.PaymentId,
                account.AccountId,
                account.WalletId,
                new Money(notification.Fee)),
            ct);
    }
}
