using MediatR;
using PayLink.AccountsWallet.Application.Services;
using PayLink.Contracts.Data;

namespace PayLink.AccountsWallet.Application.Commands.DebitWallet;

internal sealed class DebitWalletHandler(WalletService walletService, IApplicationDbContext db)
    : IRequestHandler<DebitWalletCommand>
{
    public async Task Handle(DebitWalletCommand request, CancellationToken ct)
    {
        await walletService.DebitAsync(request.WalletId, request.Amount, request.Reference, ct);
        await db.SaveChangesAsync(ct);
    }
}
