using MediatR;
using PayLink.Contracts.Data;
using PayLink.Contracts.Wallet;

namespace PayLink.AccountsWallet.Application.Commands.DebitWallet;

internal sealed class DebitWalletHandler(IWalletService walletService, IApplicationDbContext db)
    : IRequestHandler<DebitWalletCommand>
{
    public async Task Handle(DebitWalletCommand request, CancellationToken ct)
    {
        await walletService.DebitAsync(request.WalletId, request.Amount, request.Reference, ct);
        await db.SaveChangesAsync(ct);
    }
}
