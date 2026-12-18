using MediatR;
using Microsoft.Extensions.Logging;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.AccountsWallet.Domain.Exceptions;
using PayLink.Contracts.Data;
using PayLink.Contracts.Payments;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;

namespace PayLink.AccountsWallet.Application.EventHandlers;

/// <summary>
/// FR-27 / Decision #4: credits the payer's available wallet balance when Support approves a
/// post-completion refund. Idempotent on <c>refund:{PaymentId}</c> for at-least-once Outbox delivery.
/// </summary>
internal sealed class RefundApprovedEventHandler(
    IWalletRepository wallets,
    IApplicationDbContext db,
    TimeProvider clock,
    ILogger<RefundApprovedEventHandler> logger) : INotificationHandler<RefundApprovedEvent>
{
    public async Task Handle(RefundApprovedEvent notification, CancellationToken ct)
    {
        var walletId = await wallets.GetWalletIdByAccountIdAsync(notification.AccountId, ct)
                       ?? throw new NotFoundException($"Wallet for account {notification.AccountId} was not found.");

        var wallet = await wallets.GetByIdWithEntriesAsync(walletId, ct)
                     ?? throw new WalletNotFoundException(walletId);

        var reference = $"refund:{notification.PaymentId}";
        if (wallet.Entries.Any(e => e.Type == LedgerEntryType.Credit && e.Reference == reference))
        {
            logger.LogInformation(
                "Refund for payment {PaymentId} already credited to wallet {WalletId} - ignoring duplicate.",
                notification.PaymentId, walletId);
            return;
        }

        wallet.Credit(new Money(notification.Amount), reference, clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
    }
}
