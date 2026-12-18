using PayLink.AccountsWallet.Application.Services;
using PayLink.AccountsWallet.Domain.Entities;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.AccountsWallet.Domain.Exceptions;
using PayLink.Contracts.Wallet;
using PayLink.Shared.Exceptions;
using PayLink.UnitTests.Support;
using Xunit;
using static PayLink.UnitTests.AccountsWallet.TestData;

namespace PayLink.UnitTests.AccountsWallet;

public class WalletServiceTests
{
    private readonly FakeAccountRepository _accounts = new();
    private readonly FakeWalletRepository _wallets = new();
    private readonly WalletService _service;

    public WalletServiceTests()
        => _service = new WalletService(_wallets, _accounts, new FixedTimeProvider(new DateTimeOffset(Now)));

    private Wallet Seed(decimal balance, bool blocked = false)
    {
        var account = Account.Register("01012345678", "Sara", AccountType.Customer, "hash", Now);
        if (blocked) account.Block("test");
        var wallet = Wallet.Create(account.Id, "EGP", Now);
        if (balance > 0m) wallet.Credit(M(balance), "topup:seed", Now);
        _accounts.Items.Add(account);
        _wallets.Items.Add(wallet);
        return wallet;
    }

    [Fact]
    public async Task Hold_then_capture_follows_the_payment_flow()
    {
        var wallet = Seed(1000m);
        var paymentId = Guid.NewGuid();

        Assert.True(await _service.HoldFundsAsync(wallet.AccountId, paymentId, 352.50m));
        await _service.CaptureHoldAsync(wallet.AccountId, paymentId, 352.50m);

        Assert.Equal(647.50m, wallet.Available.Amount);
        Assert.Equal(0m, wallet.Held.Amount);
    }

    [Fact]
    public async Task Hold_on_a_blocked_account_is_refused()
    {
        var wallet = Seed(1000m, blocked: true);

        await Assert.ThrowsAnyAsync<AccountBlockedException>(
            () => _service.HoldFundsAsync(wallet.AccountId, Guid.NewGuid(), 10m));
        Assert.Equal(1000m, wallet.Available.Amount);
    }

    [Fact]
    public async Task Hold_with_insufficient_funds_returns_false_without_changing_the_balance()
    {
        var wallet = Seed(50m);

        var held = await _service.HoldFundsAsync(wallet.AccountId, Guid.NewGuid(), 100m);

        Assert.False(held);
        Assert.Equal(50m, wallet.Available.Amount);
        Assert.Equal(0m, wallet.Held.Amount);
    }

    [Fact]
    public async Task Release_is_still_allowed_on_a_blocked_account()
    {
        var wallet = Seed(1000m);
        var paymentId = Guid.NewGuid();
        await _service.HoldFundsAsync(wallet.AccountId, paymentId, 100m);
        _accounts.Items.Single().Block("fraud review");

        await _service.ReleaseHoldAsync(wallet.AccountId, paymentId, 100m);

        Assert.Equal(1000m, wallet.Available.Amount);
    }

    [Fact]
    public async Task Account_without_a_wallet_throws_not_found()
        => await Assert.ThrowsAnyAsync<NotFoundException>(
            () => _service.HoldFundsAsync(Guid.NewGuid(), Guid.NewGuid(), 10m));

    [Fact]
    public async Task Commission_credit_is_written_as_a_Commission_entry()
    {
        var wallet = Seed(0m);

        await _service.CreditAsync(wallet.Id, M(1.00m), "commission:p1", CreditType.Commission);

        Assert.Equal(LedgerEntryType.Commission, wallet.Entries.Last().Type);
        Assert.Equal(1.00m, wallet.Available.Amount);
    }
}
