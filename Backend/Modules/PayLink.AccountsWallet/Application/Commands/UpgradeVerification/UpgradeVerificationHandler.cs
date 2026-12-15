using MediatR;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.Contracts.Data;
using PayLink.Shared.Exceptions;

namespace PayLink.AccountsWallet.Application.Commands.UpgradeVerification;

internal sealed class UpgradeVerificationHandler(IAccountRepository accounts, IApplicationDbContext db)
    : IRequestHandler<UpgradeVerificationCommand>
{
    public async Task Handle(UpgradeVerificationCommand request, CancellationToken ct)
    {
        var account = await accounts.GetByIdAsync(request.AccountId, ct)
                      ?? throw new NotFoundException($"Account {request.AccountId} was not found.");

        account.UpgradeToVerified();
        await db.SaveChangesAsync(ct);
    }
}
