namespace PayLink.AccountsWallet.Domain.Enums;

/// <summary>
/// Also the role: <c>Type.ToString()</c> is written to the JWT "role" claim (names match PayLinkRoles).
/// Customers pay bills; Agents operate a terminal and earn commission (FR-17);
/// Support blocks/unblocks and verifies (FR-21, FR-2); Admin manages fees and creates staff/agent accounts.
/// </summary>
public enum AccountType
{
    Customer = 0,
    Agent = 1,
    Support = 2,
    Admin = 3
}
