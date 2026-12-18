using System.Security.Claims;
using PayLink.Contracts.Security;

namespace PayLink.Host.Security;

internal sealed class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public Guid? AccountId => ParseGuidClaim(PayLinkClaims.AccountId);

    public Guid? WalletId => ParseGuidClaim(PayLinkClaims.WalletId);

    public string? Role => IsAuthenticated ? Principal?.FindFirst(PayLinkClaims.Role)?.Value : null;

    public bool IsInRole(string role)
        => IsAuthenticated && string.Equals(Role, role, StringComparison.Ordinal);

    private Guid? ParseGuidClaim(string claimType)
    {
        if (!IsAuthenticated)
            return null;

        var raw = Principal?.FindFirst(claimType)?.Value;
        return Guid.TryParse(raw, out var id) ? id : null;
    }
}
