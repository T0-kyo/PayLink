using MediatR;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.Contracts.Data;
using PayLink.Shared.Exceptions;

namespace PayLink.AccountsWallet.Application.Commands.BlockAccount;

internal sealed class BlockAccountHandler(IAccountRepository accounts, IApplicationDbContext db)
    : IRequestHandler<BlockAccountCommand>
{
    public async Task Handle(BlockAccountCommand request, CancellationToken ct)
    {
        var account = await accounts.GetByIdAsync(request.AccountId, ct)
                      ?? throw new NotFoundException($"Account {request.AccountId} was not found.");

        account.Block(request.Reason);
        await db.SaveChangesAsync(ct);
    }
}
