namespace PayLink.Contracts.Security;

public sealed record AccessToken(string Value, DateTime ExpiresAtUtc);

/// <summary>
/// Issues the signed access token after the Accounts module has verified the credentials.
/// Implemented by the Host so signing keys and validation settings live in exactly one place.
/// </summary>
public interface ITokenIssuer
{
    AccessToken Issue(Guid accountId, string role, Guid walletId);
}
