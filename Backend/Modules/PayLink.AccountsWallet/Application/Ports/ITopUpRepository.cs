using PayLink.AccountsWallet.Domain.Entities;

namespace PayLink.AccountsWallet.Application.Ports;

public interface ITopUpRepository
{
    void Add(TopUp topUp);
}
