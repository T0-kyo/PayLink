using Microsoft.EntityFrameworkCore;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.AccountsWallet.Domain.Entities;
using PayLink.Contracts.Data;

namespace PayLink.AccountsWallet.Infrastructure.Persistence.Repositories;

internal sealed class WalletRepository(IApplicationDbContext db) : IWalletRepository
{
    public Task<Wallet?> GetByIdWithEntriesAsync(Guid walletId, CancellationToken ct)
        => db.Set<Wallet>()
            .Include(w => w.Entries)
            .FirstOrDefaultAsync(w => w.Id == walletId, ct);

    public void Add(Wallet wallet) => db.Set<Wallet>().Add(wallet);
}
