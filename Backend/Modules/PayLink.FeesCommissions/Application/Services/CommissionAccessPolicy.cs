using PayLink.Contracts.Security;
using PayLink.Shared.Exceptions;

namespace PayLink.FeesCommissions.Application.Services;

/// <summary>Who may read which commissions. The agent id comes from the validated token, never from the query string.</summary>
internal sealed class CommissionAccessPolicy(ICurrentUser user)
{
    /// <returns>The agent id the query must be restricted to (null = no restriction, staff only).</returns>
    public Guid? ResolveAgentFilter(Guid? requestedAgentId)
    {
        if (!user.IsAuthenticated || user.AccountId is null)
            throw new UnauthorizedException("Authentication is required.");

        if (user.IsInRole(PayLinkRoles.Support) || user.IsInRole(PayLinkRoles.Admin))
            return requestedAgentId;

        if (user.IsInRole(PayLinkRoles.Agent))
        {
            if (requestedAgentId is not null && requestedAgentId != user.AccountId)
                throw new ForbiddenException("Agents can only view their own commissions.");

            return user.AccountId;
        }

        throw new ForbiddenException("You are not allowed to view commissions.");
    }
}
