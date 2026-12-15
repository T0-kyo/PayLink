using PayLink.AccountsWallet.Domain.Entities;

namespace PayLink.AccountsWallet.Application.Ports;

public interface IWalletRepository
{
    /// <summary>Loads the wallet TOGETHER with its ledger entries (needed to enforce balance rules).</summary>
    Task<Wallet?> GetByIdWithEntriesAsync(Guid walletId, CancellationToken ct);
    void Add(Wallet wallet);
}
