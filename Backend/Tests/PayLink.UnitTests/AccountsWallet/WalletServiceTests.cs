using PayLink.AccountsWallet.Application.Services;
using PayLink.AccountsWallet.Domain.Entities;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.AccountsWallet.Domain.Exceptions;
using PayLink.Contracts.Wallet;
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
        var account = Account.Register("01012345678", "Sara", AccountType.Customer, Now);
        if (blocked) account.Block("test");
        var wallet = Wallet.Create(account.Id, "EGP", Now);
        if (balance > 0m) wallet.Credit(M(balance), "topup:seed", Now);
        _accounts.Items.Add(account);
        _wallets.Items.Add(wallet);
        return wallet;
    }

    [Fact]
    public async Task Hold_then_Debit_follows_the_payment_flow()
    {
        var wallet = Seed(1000m);

        await _service.HoldAsync(wallet.Id, M(352.50m), "payment:1");
        await _service.DebitAsync(wallet.Id, M(352.50m), "payment:1");

        var balance = await _service.GetBalanceAsync(wallet.Id);
        Assert.Equal(647.50m, balance.Available.Amount);
        Assert.Equal(0m, balance.Held.Amount);
    }

    [Fact]
    public async Task Hold_on_a_blocked_account_is_refused()
    {
        var wallet = Seed(1000m, blocked: true);

        await Assert.ThrowsAnyAsync<AccountBlockedException>(() => _service.HoldAsync(wallet.Id, M(10m), "payment:1"));
        Assert.Equal(1000m, wallet.Available.Amount);
    }

    [Fact]
    public async Task Release_is_still_allowed_on_a_blocked_account()
    {
        var wallet = Seed(1000m);
        await _service.HoldAsync(wallet.Id, M(100m), "payment:1");
        _accounts.Items.Single().Block("fraud review");

        await _service.ReleaseAsync(wallet.Id, M(100m), "payment:1");

        Assert.Equal(1000m, wallet.Available.Amount);
    }

    [Fact]
    public async Task Unknown_wallet_is_a_WalletNotFoundException()
        => await Assert.ThrowsAnyAsync<WalletNotFoundException>(() => _service.HoldAsync(Guid.NewGuid(), M(10m), "x"));

    [Fact]
    public async Task Commission_credit_is_written_as_a_Commission_entry()
    {
        var wallet = Seed(0m);

        await _service.CreditAsync(wallet.Id, M(1.00m), "commission:p1", CreditType.Commission);

        Assert.Equal(LedgerEntryType.Commission, wallet.Entries.Last().Type);
        Assert.Equal(1.00m, wallet.Available.Amount);
    }
}
