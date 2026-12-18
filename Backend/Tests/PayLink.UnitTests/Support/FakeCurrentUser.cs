using PayLink.Contracts.Security;

namespace PayLink.UnitTests.Support;

public sealed class FakeCurrentUser : ICurrentUser
{
    public bool IsAuthenticated { get; set; }
    public Guid? AccountId { get; set; }
    public Guid? WalletId { get; set; }
    public string? Role { get; set; }

    public bool IsInRole(string role)
        => IsAuthenticated && string.Equals(Role, role, StringComparison.Ordinal);

    public static FakeCurrentUser Anonymous() => new()
    {
        IsAuthenticated = false,
        AccountId = null,
        WalletId = null,
        Role = null
    };

    public static FakeCurrentUser As(string role, Guid? accountId = null, Guid? walletId = null) => new()
    {
        IsAuthenticated = true,
        AccountId = accountId ?? Guid.NewGuid(),
        WalletId = walletId ?? Guid.NewGuid(),
        Role = role
    };
}
