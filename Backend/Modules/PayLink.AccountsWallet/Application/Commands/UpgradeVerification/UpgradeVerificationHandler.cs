using MediatR;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.AccountsWallet.Domain.Exceptions;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Data;
using PayLink.Contracts.Outbox;

namespace PayLink.AccountsWallet.Application.Commands.UpgradeVerification;

internal sealed class UpgradeVerificationHandler(
    IAccountRepository accounts, IOutboxWriter outbox, IApplicationDbContext db, TimeProvider clock)
    : IRequestHandler<UpgradeVerificationCommand>
{
    public async Task Handle(UpgradeVerificationCommand request, CancellationToken ct)
    {
        var account = await accounts.GetByIdAsync(request.AccountId, ct)
                      ?? throw new AccountNotFoundException(request.AccountId);

        var now = clock.GetUtcNow().UtcDateTime;
        var wasBasic = account.VerificationLevel != VerificationLevel.Verified;
        account.UpgradeToVerified(now);

        if (wasBasic)
            outbox.Enqueue(new AccountVerifiedEvent(account.Id, account.Phone, now));

        await db.SaveChangesAsync(ct);
    }
}
