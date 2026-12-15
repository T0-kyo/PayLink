using MediatR;
using PayLink.Contracts.Data;
using PayLink.Contracts.Wallet;

namespace PayLink.AccountsWallet.Application.Commands.ReleaseFunds;

internal sealed class ReleaseFundsHandler(IWalletService walletService, IApplicationDbContext db)
    : IRequestHandler<ReleaseFundsCommand>
{
    public async Task Handle(ReleaseFundsCommand request, CancellationToken ct)
    {
        await walletService.ReleaseAsync(request.WalletId, request.Amount, request.Reference, ct);
        await db.SaveChangesAsync(ct);
    }
}
