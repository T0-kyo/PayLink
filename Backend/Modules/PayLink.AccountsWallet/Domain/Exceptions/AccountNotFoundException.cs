using PayLink.Shared.Exceptions;

namespace PayLink.AccountsWallet.Domain.Exceptions;

public sealed class AccountNotFoundException : NotFoundException
{
    public AccountNotFoundException(Guid accountId)
        : base($"Account {accountId} was not found.")
    {
    }
}
