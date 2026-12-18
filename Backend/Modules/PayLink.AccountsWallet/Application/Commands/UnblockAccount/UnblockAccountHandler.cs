using MediatR;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Data;
using PayLink.Contracts.Outbox;
using PayLink.Shared.Exceptions;

namespace PayLink.AccountsWallet.Application.Commands.UnblockAccount;

internal sealed class UnblockAccountHandler(
    IAccountRepository accounts, IOutboxWriter outbox, IApplicationDbContext db, TimeProvider clock)
    : IRequestHandler<UnblockAccountCommand>
{
    public async Task Handle(UnblockAccountCommand request, CancellationToken ct)
    {
        var account = await accounts.GetByIdAsync(request.AccountId, ct)
                      ?? throw new NotFoundException($"Account {request.AccountId} was not found.");

        var wasBlocked = account.IsBlocked;
        account.Unblock();

        if (wasBlocked)
            outbox.Enqueue(new AccountUnblockedEvent(account.Id, account.Phone, clock.GetUtcNow().UtcDateTime));

        await db.SaveChangesAsync(ct);
    }
}
