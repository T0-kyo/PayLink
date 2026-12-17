using Microsoft.EntityFrameworkCore;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.AccountsWallet.Domain.Entities;
using PayLink.Contracts.Data;

namespace PayLink.AccountsWallet.Infrastructure.Persistence.Repositories;

internal sealed class AccountRepository(IApplicationDbContext db) : IAccountRepository
{
    public Task<Account?> GetByIdAsync(Guid accountId, CancellationToken ct)
        => db.Set<Account>().FirstOrDefaultAsync(a => a.Id == accountId, ct);

    public Task<Account?> GetByPhoneAsync(string phone, CancellationToken ct)
        => db.Set<Account>().FirstOrDefaultAsync(a => a.Phone == phone, ct);

    public Task<bool> ExistsByPhoneAsync(string phone, CancellationToken ct)
        => db.Set<Account>().AnyAsync(a => a.Phone == phone, ct);

    public void Add(Account account) => db.Set<Account>().Add(account);
}
