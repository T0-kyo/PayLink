namespace PayLink.Contracts.Security;

/// <summary>Claim names inside the access token (raw JWT names – the Host disables claim-type remapping).</summary>
public static class PayLinkClaims
{
    public const string AccountId = "sub";
    public const string Role = "role";
    public const string WalletId = "wallet_id";
}
