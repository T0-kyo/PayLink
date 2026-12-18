namespace PayLink.Contracts.Security;

/// <summary>Authorization policy names. The policies themselves are registered once, in the Host (AddPayLinkSecurity).</summary>
public static class PayLinkPolicies
{
    /// <summary>Any signed-in user.</summary>
    public const string Authenticated = "PayLink.Authenticated";

    /// <summary>Support or Admin (back-office staff).</summary>
    public const string Staff = "PayLink.Staff";

    public const string AdminOnly = "PayLink.AdminOnly";

    public const string AgentOnly = "PayLink.AgentOnly";
}
