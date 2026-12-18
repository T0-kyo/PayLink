using PayLink.Contracts.Accounts;

namespace PayLink.Notifications.Infrastructure.Adapters;

/// <summary>
/// Temporary adapter until the Accounts &amp; Wallet module provides the real IAccountContactService.
/// DELETE this class (and the TryAddScoped line in NotificationsModule) when that module lands.
/// </summary>
internal sealed class StubAccountContactService : IAccountContactService
{
    public Task<AccountContact?> GetContactAsync(Guid accountId, CancellationToken ct = default) =>
        Task.FromResult<AccountContact?>(new AccountContact(
            PhoneNumber: "+201000000000",
            DeviceToken: $"device-{accountId:N}",
            EmailAddress: $"{accountId:N}@example.test"));
}
