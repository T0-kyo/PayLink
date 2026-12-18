namespace PayLink.Contracts.Security;

/// <summary>Role names carried in the JWT "role" claim. They equal the Accounts module's AccountType names.</summary>
public static class PayLinkRoles
{
    public const string Customer = "Customer";
    public const string Agent = "Agent";
    public const string Support = "Support";
    public const string Admin = "Admin";
}
