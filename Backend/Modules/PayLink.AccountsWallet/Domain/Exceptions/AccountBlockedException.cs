using PayLink.Shared.Exceptions;

namespace PayLink.AccountsWallet.Domain.Exceptions;

/// <summary>Business rule violation → HTTP 400 (DomainException).</summary>
public sealed class AccountBlockedException : DomainException
{
    public AccountBlockedException(Guid accountId)
        : base($"Account {accountId} is blocked.")
    {
    }
}
