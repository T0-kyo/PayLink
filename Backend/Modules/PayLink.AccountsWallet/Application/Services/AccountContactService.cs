using PayLink.AccountsWallet.Application.Ports;
using PayLink.Contracts.Accounts;

namespace PayLink.AccountsWallet.Application.Services;

/// <summary>
/// Real cross-module contact lookup for Notifications (replaces StubAccountContactService via TryAddScoped).
/// Returns the account's real phone number for SMS delivery; DeviceToken and EmailAddress are null until
/// those fields are added to the Account aggregate.
/// </summary>
internal sealed class AccountContactService(IAccountRepository accounts) : IAccountContactService
{
    public async Task<AccountContact?> GetContactAsync(Guid accountId, CancellationToken ct = default)
    {
        var account = await accounts.GetByIdAsync(accountId, ct);
        return account is null
            ? null
            : new AccountContact(account.Phone, DeviceToken: null, EmailAddress: null);
    }
}
