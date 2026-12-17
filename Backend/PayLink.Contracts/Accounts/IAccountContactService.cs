namespace PayLink.Contracts.Accounts;

public record AccountContact(string? PhoneNumber, string? DeviceToken);

/// <summary>
/// Implemented by the Accounts &amp; Wallet module. Notifications uses it to find out where to send a message,
/// because Notifications is not allowed to read the ACCOUNTS table directly.
/// </summary>
public interface IAccountContactService
{
    Task<AccountContact?> GetContactAsync(Guid accountId, CancellationToken ct = default);
}
