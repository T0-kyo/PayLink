using MediatR;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.AccountsWallet.Domain.Exceptions;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Data;
using PayLink.Contracts.Outbox;

namespace PayLink.AccountsWallet.Application.Commands.BlockAccount;

/// <summary>Role gate (Support/Admin) is the endpoint policy. Publishes AccountBlockedEvent through the outbox.</summary>
internal sealed class BlockAccountHandler(
    IAccountRepository accounts, IOutboxWriter outbox, IApplicationDbContext db, TimeProvider clock)
    : IRequestHandler<BlockAccountCommand>
{
    public async Task Handle(BlockAccountCommand request, CancellationToken ct)
    {
        var account = await accounts.GetByIdAsync(request.AccountId, ct)
                      ?? throw new AccountNotFoundException(request.AccountId);

        var now = clock.GetUtcNow().UtcDateTime;
        account.Block(request.Reason, now);
        outbox.Enqueue(new AccountBlockedEvent(account.Id, account.Phone, request.Reason, now));

        await db.SaveChangesAsync(ct);
    }
}
