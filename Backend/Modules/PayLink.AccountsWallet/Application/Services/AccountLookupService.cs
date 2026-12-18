using PayLink.AccountsWallet.Application.Ports;
using PayLink.Contracts.Accounts;

namespace PayLink.AccountsWallet.Application.Services;

/// <summary>
/// Cross-module read port so Fees &amp; Commissions can determine whether a payment's account
/// is an Agent and obtain its WalletId without querying Accounts/Wallets tables directly.
/// </summary>
internal sealed class AccountLookupService(
    IAccountRepository accounts,
    IWalletRepository wallets) : IAccountLookupService
{
    public async Task<AccountWalletSummary?> GetByIdAsync(Guid accountId, CancellationToken ct = default)
    {
        var account = await accounts.GetByIdAsync(accountId, ct);
        if (account is null)
            return null;

        var walletId = await wallets.GetWalletIdByAccountIdAsync(accountId, ct);
        if (walletId is null)
            return null;

        return new AccountWalletSummary(account.Id, walletId.Value, account.Type.ToString(), account.IsBlocked);
    }
}
