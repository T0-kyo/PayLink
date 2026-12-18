using PayLink.Shared.ValueObjects;

namespace PayLink.Contracts.Wallet;

/// <summary>
/// Cross-module port for crediting a wallet (e.g., agent commissions from Fees &amp; Commissions).
/// Joins the caller's Unit of Work (<c>IApplicationDbContext</c>) and never calls <c>SaveChangesAsync</c>.
/// </summary>
public interface IWalletCreditService
{
    Task CreditAsync(
        Guid walletId,
        Money amount,
        string reference,
        CreditType type = CreditType.Standard,
        CancellationToken ct = default);
}
