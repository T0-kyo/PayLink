using MediatR;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Data;
using PayLink.Shared.Exceptions;

namespace PayLink.AccountsWallet.Application.Commands.BlockAccount;

/// <summary>Role gate (Support/Admin) is the endpoint policy. Publishes AccountBlockedEvent through the outbox.</summary>
internal sealed class BlockAccountHandler(
    IAccountRepository accounts, IOutbox outbox, IApplicationDbContext db, TimeProvider clock)
    : IRequestHandler<BlockAccountCommand>
{
    public async Task Handle(BlockAccountCommand request, CancellationToken ct)
    {
        var account = await accounts.GetByIdAsync(request.AccountId, ct)
                      ?? throw new NotFoundException($"Account {request.AccountId} was not found.");

        var wasBlocked = account.IsBlocked;
        account.Block(request.Reason);

        if (!wasBlocked) // idempotent: only announce a real state change
            outbox.Enqueue(new AccountBlockedEvent(account.Id, account.Phone, request.Reason, clock.GetUtcNow().UtcDateTime));

        await db.SaveChangesAsync(ct);
    }
}
