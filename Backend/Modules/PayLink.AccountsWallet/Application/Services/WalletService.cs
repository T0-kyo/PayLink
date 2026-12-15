using PayLink.AccountsWallet.Application.Ports;
using PayLink.AccountsWallet.Domain.Entities;
using PayLink.AccountsWallet.Domain.Exceptions;
using PayLink.Contracts.Wallet;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;

namespace PayLink.AccountsWallet.Application.Services;

/// <summary>
/// The synchronous port other modules use (Payment Processing, Fees &amp; Commissions).
/// It joins the CALLER's unit of work: it loads, mutates the tracked aggregate and returns.
/// It NEVER calls SaveChangesAsync – only the top-level handler does (guardrail #4), so if the
/// orchestrator throws later, the hold/debit is rolled back with everything else.
/// </summary>
internal sealed class WalletService(
    IWalletRepository wallets,
    IAccountRepository accounts,
    TimeProvider clock) : IWalletService
{
    public async Task HoldAsync(Guid walletId, Money amount, string reference, CancellationToken ct = default)
    {
        var wallet = await LoadWalletAsync(walletId, ct);

        // Defence in depth: the Fraud chain blocks blocked accounts earlier, but money must
        // never move on a blocked account even if a caller forgets that check.
        var account = await accounts.GetByIdAsync(wallet.AccountId, ct)
                      ?? throw new NotFoundException($"Account {wallet.AccountId} was not found.");
        account.EnsureNotBlocked();

        wallet.Hold(amount, reference, Now);
    }

    public async Task ReleaseAsync(Guid walletId, Money amount, string reference, CancellationToken ct = default)
    {
        var wallet = await LoadWalletAsync(walletId, ct);
        wallet.Release(amount, reference, Now); // allowed on blocked accounts: it returns the customer's own money
    }

    public async Task DebitAsync(Guid walletId, Money amount, string reference, CancellationToken ct = default)
    {
        var wallet = await LoadWalletAsync(walletId, ct);
        wallet.Debit(amount, reference, Now);
    }

    public async Task CreditAsync(
        Guid walletId, Money amount, string reference, CreditType type = CreditType.Standard, CancellationToken ct = default)
    {
        var wallet = await LoadWalletAsync(walletId, ct);

        if (type == CreditType.Commission)
            wallet.CreditCommission(amount, reference, Now);
        else
            wallet.Credit(amount, reference, Now);
    }

    public async Task<WalletBalance> GetBalanceAsync(Guid walletId, CancellationToken ct = default)
    {
        var wallet = await LoadWalletAsync(walletId, ct);
        var balance = wallet.Balance;
        return new WalletBalance(balance.Available, balance.Held);
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private async Task<Wallet> LoadWalletAsync(Guid walletId, CancellationToken ct)
        => await wallets.GetByIdWithEntriesAsync(walletId, ct) ?? throw new WalletNotFoundException(walletId);
}
