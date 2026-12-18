using MediatR;
using PayLink.AccountsWallet.Application.Services;
using PayLink.Contracts.Data;

namespace PayLink.AccountsWallet.Application.Commands.ReleaseFunds;

internal sealed class ReleaseFundsHandler(WalletService walletService, IApplicationDbContext db)
    : IRequestHandler<ReleaseFundsCommand>
{
    public async Task Handle(ReleaseFundsCommand request, CancellationToken ct)
    {
        await walletService.ReleaseAsync(request.WalletId, request.Amount, request.Reference, ct);
        await db.SaveChangesAsync(ct);
    }
}
