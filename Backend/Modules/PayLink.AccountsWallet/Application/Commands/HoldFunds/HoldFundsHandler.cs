using MediatR;
using PayLink.Contracts.Data;
using PayLink.Contracts.Wallet;

namespace PayLink.AccountsWallet.Application.Commands.HoldFunds;

internal sealed class HoldFundsHandler(IWalletService walletService, IApplicationDbContext db)
    : IRequestHandler<HoldFundsCommand>
{
    public async Task Handle(HoldFundsCommand request, CancellationToken ct)
    {
        await walletService.HoldAsync(request.WalletId, request.Amount, request.Reference, ct);
        await db.SaveChangesAsync(ct); // top-level handler → the single save point
    }
}
