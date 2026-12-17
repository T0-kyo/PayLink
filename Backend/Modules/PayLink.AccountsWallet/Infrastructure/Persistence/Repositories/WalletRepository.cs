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

    public async Task<Guid?> GetWalletIdByAccountIdAsync(Guid accountId, CancellationToken ct)
    {
        var id = await db.Set<Wallet>()
            .AsNoTracking()
            .Where(w => w.AccountId == accountId)
            .Select(w => w.Id)
            .FirstOrDefaultAsync(ct);

        return id == Guid.Empty ? null : id;
    }

    public void Add(Wallet wallet) => db.Set<Wallet>().Add(wallet);
}
