using PayLink.Shared.Exceptions;

namespace PayLink.AccountsWallet.Domain.Exceptions;

/// <summary>→ HTTP 404 (NotFoundException).</summary>
public sealed class WalletNotFoundException : NotFoundException
{
    public WalletNotFoundException(Guid walletId)
        : base($"Wallet {walletId} was not found.")
    {
    }
}
