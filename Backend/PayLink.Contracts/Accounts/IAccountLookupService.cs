namespace PayLink.Contracts.Accounts;

/// <summary>Read-only projection of an account and its wallet for cross-module coordination.</summary>
public sealed record AccountWalletSummary(
    Guid AccountId,
    Guid WalletId,
    string Role,
    bool IsBlocked,
    bool IsVerified = false);

/// <summary>
/// Cross-module port exposed by Accounts &amp; Wallet so other modules (e.g., Fees &amp; Commissions)
/// can inspect account roles and wallet IDs without querying tables they do not own.
/// </summary>
public interface IAccountLookupService
{
    Task<AccountWalletSummary?> GetByIdAsync(Guid accountId, CancellationToken ct = default);
}
