using PayLink.Contracts.Security;
using PayLink.Shared.Exceptions;

namespace PayLink.AccountsWallet.Application.Services;

/// <summary>
/// AUTHORIZATION at resource level ("is this MY wallet?"). Role-level rules (e.g. Admin only) are enforced by
/// endpoint policies; ownership needs the resource id, so it is checked here, inside the HTTP-facing handlers.
/// The caller identity comes from the validated token via <see cref="ICurrentUser"/> – never from the request body.
/// </summary>
internal sealed class AccessGuard(ICurrentUser user)
{
    public bool IsStaff => user.IsInRole(PayLinkRoles.Support) || user.IsInRole(PayLinkRoles.Admin);

    /// <summary>The wallet's owner, or back-office staff (read access only – see callers).</summary>
    public void EnsureCanReadWallet(Guid walletId)
    {
        EnsureAuthenticated();
        if (IsStaff || user.WalletId == walletId)
            return;

        throw new ForbiddenException("You are not allowed to access this wallet.");
    }

    /// <summary>Only the owner – used for operations that spend or add the owner's own money.</summary>
    public Guid EnsureOwnsWallet(Guid walletId)
    {
        EnsureAuthenticated();
        if (user.WalletId == walletId)
            return user.AccountId!.Value;

        throw new ForbiddenException("You are not allowed to use this wallet.");
    }

    public void EnsureCanReadAccount(Guid accountId)
    {
        EnsureAuthenticated();
        if (IsStaff || user.AccountId == accountId)
            return;

        throw new ForbiddenException("You are not allowed to view this account.");
    }

    /// <summary>The authenticated agent performing the request (id taken from the token, so it cannot be spoofed).</summary>
    public Guid EnsureAgent()
    {
        EnsureAuthenticated();
        if (!user.IsInRole(PayLinkRoles.Agent))
            throw new ForbiddenException("Only an agent can perform this operation.");

        return user.AccountId!.Value;
    }

    public void EnsureStaff()
    {
        EnsureAuthenticated();
        if (!IsStaff)
            throw new ForbiddenException("Only Support or Admin staff can perform this operation.");
    }

    public void EnsureAdmin()
    {
        EnsureAuthenticated();
        if (!user.IsInRole(PayLinkRoles.Admin))
            throw new ForbiddenException("Only an Admin can perform this operation.");
    }

    private void EnsureAuthenticated()
    {
        if (!user.IsAuthenticated || user.AccountId is null)
            throw new UnauthorizedException("Authentication is required.");
    }
}
