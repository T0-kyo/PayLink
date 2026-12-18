namespace PayLink.Contracts.Security;

/// <summary>
/// The caller of the current request, as proven by the validated JWT. Implemented by the Host.
/// Outside an HTTP request (outbox dispatch, background jobs) it reports "not authenticated" –
/// that is why only HTTP-facing handlers authorise against it and internal commands do not.
/// </summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    Guid? AccountId { get; }
    Guid? WalletId { get; }
    string? Role { get; }
    bool IsInRole(string role);
}
