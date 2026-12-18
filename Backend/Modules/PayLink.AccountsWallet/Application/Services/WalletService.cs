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
    TimeProvider clock) : IWalletService, IWalletCreditService
{
    public async Task HoldAsync(Guid walletId, Money amount, string reference, CancellationToken ct = default)
    {
        var wallet = await LoadWalletAsync(walletId, ct);
        wallet.Hold(amount, reference, Now);
    }

    public async Task ReleaseAsync(Guid walletId, Money amount, string reference, CancellationToken ct = default)
    {
        var wallet = await LoadWalletAsync(walletId, ct);
        wallet.Release(amount, reference, Now);
    }

    public async Task DebitAsync(Guid walletId, Money amount, string reference, CancellationToken ct = default)
    {
        var wallet = await LoadWalletAsync(walletId, ct);
        wallet.Debit(amount, reference, Now);
    }

    public async Task<bool> HoldFundsAsync(
        Guid accountId,
        Guid paymentId,
        decimal amount,
        CancellationToken ct = default)
    {
        var wallet = await LoadWalletForAccountAsync(accountId, ct);

        var account = await accounts.GetByIdAsync(accountId, ct)
                      ?? throw new AccountNotFoundException(accountId);
        account.EnsureNotBlocked();

        try
        {
            wallet.Hold(new Money(amount), PaymentReference(paymentId), Now);
            return true;
        }
        catch (InsufficientFundsException)
        {
            return false;
        }
    }

    public async Task CaptureHoldAsync(
        Guid accountId,
        Guid paymentId,
        decimal amount,
        CancellationToken ct = default)
    {
        var wallet = await LoadWalletForAccountAsync(accountId, ct);
        wallet.Debit(new Money(amount), PaymentReference(paymentId), Now);
    }

    public async Task ReleaseHoldAsync(
        Guid accountId,
        Guid paymentId,
        decimal amount,
        CancellationToken ct = default)
    {
        var wallet = await LoadWalletForAccountAsync(accountId, ct);
        wallet.Release(new Money(amount), PaymentReference(paymentId), Now);
    }

    public async Task CreditAsync(
        Guid walletId,
        Money amount,
        string reference,
        CreditType type = CreditType.Standard,
        CancellationToken ct = default)
    {
        var wallet = await LoadWalletAsync(walletId, ct);

        switch (type)
        {
            case CreditType.Standard:
                wallet.Credit(amount, reference, Now);
                break;
            case CreditType.Commission:
                wallet.CreditCommission(amount, reference, Now);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown wallet credit type.");
        }
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private static string PaymentReference(Guid paymentId) => paymentId.ToString("D");

    private async Task<Wallet> LoadWalletForAccountAsync(Guid accountId, CancellationToken ct)
    {
        var walletId = await wallets.GetWalletIdByAccountIdAsync(accountId, ct)
                       ?? throw new NotFoundException($"Wallet for account {accountId} was not found.");
        return await LoadWalletAsync(walletId, ct);
    }

    private async Task<Wallet> LoadWalletAsync(Guid walletId, CancellationToken ct)
        => await wallets.GetByIdWithEntriesAsync(walletId, ct) ?? throw new WalletNotFoundException(walletId);
}
