using PayLink.AccountsWallet.Application.Ports;
using PayLink.AccountsWallet.Domain.Entities;
using PayLink.Contracts.Data;

namespace PayLink.AccountsWallet.Infrastructure.Persistence.Repositories;

internal sealed class TopUpRepository(IApplicationDbContext db) : ITopUpRepository
{
    public void Add(TopUp topUp) => db.Set<TopUp>().Add(topUp);
}
