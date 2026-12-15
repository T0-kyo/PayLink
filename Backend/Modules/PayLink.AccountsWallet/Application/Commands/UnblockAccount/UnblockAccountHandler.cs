using MediatR;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.Contracts.Data;
using PayLink.Shared.Exceptions;

namespace PayLink.AccountsWallet.Application.Commands.UnblockAccount;

internal sealed class UnblockAccountHandler(IAccountRepository accounts, IApplicationDbContext db)
    : IRequestHandler<UnblockAccountCommand>
{
    public async Task Handle(UnblockAccountCommand request, CancellationToken ct)
    {
        var account = await accounts.GetByIdAsync(request.AccountId, ct)
                      ?? throw new NotFoundException($"Account {request.AccountId} was not found.");

        account.Unblock();
        await db.SaveChangesAsync(ct);
    }
}
