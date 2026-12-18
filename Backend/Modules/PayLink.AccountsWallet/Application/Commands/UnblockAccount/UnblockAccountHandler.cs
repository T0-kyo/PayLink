using MediatR;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.AccountsWallet.Domain.Exceptions;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Data;
using PayLink.Contracts.Outbox;

namespace PayLink.AccountsWallet.Application.Commands.UnblockAccount;

internal sealed class UnblockAccountHandler(
    IAccountRepository accounts, IOutboxWriter outbox, IApplicationDbContext db, TimeProvider clock)
    : IRequestHandler<UnblockAccountCommand>
{
    public async Task Handle(UnblockAccountCommand request, CancellationToken ct)
    {
        var account = await accounts.GetByIdAsync(request.AccountId, ct)
                      ?? throw new AccountNotFoundException(request.AccountId);

        var now = clock.GetUtcNow().UtcDateTime;
        var wasBlocked = account.IsBlocked;
        account.Unblock(now);

        if (wasBlocked)
            outbox.Enqueue(new AccountUnblockedEvent(account.Id, account.Phone, now));

        await db.SaveChangesAsync(ct);
    }
}
