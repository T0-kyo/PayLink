using PayLink.AccountsWallet.Domain.Entities;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.AccountsWallet.Domain.Exceptions;
using PayLink.AccountsWallet.Domain.Services;
using PayLink.Shared.Exceptions;
using Xunit;
using static PayLink.UnitTests.AccountsWallet.TestData;

namespace PayLink.UnitTests.AccountsWallet;

public class AccountTests
{
    [Fact]
    public void FR1_new_account_starts_Basic_and_unblocked()
    {
        var account = Account.Register(" 01012345678 ", " Sara ", AccountType.Customer, "hash", Now);

        Assert.Equal(VerificationLevel.Basic, account.VerificationLevel);
        Assert.False(account.IsBlocked);
        Assert.Equal("01012345678", account.Phone);
        Assert.Equal("Sara", account.Name);
    }

    [Fact]
    public void FR2_upgrade_makes_the_account_Verified_and_is_idempotent()
    {
        var account = Account.Register("01012345678", "Sara", AccountType.Customer, "hash", Now);

        account.UpgradeToVerified();
        account.UpgradeToVerified();

        Assert.Equal(VerificationLevel.Verified, account.VerificationLevel);
    }

    [Fact]
    public void FR21_block_needs_a_reason_and_blocks_money_movement()
    {
        var account = Account.Register("01012345678", "Sara", AccountType.Customer, "hash", Now);

        Assert.ThrowsAny<DomainException>(() => account.Block(" "));

        account.Block("Suspicious activity");
        Assert.True(account.IsBlocked);
        Assert.ThrowsAny<AccountBlockedException>(() => account.EnsureNotBlocked());

        account.Unblock();
        Assert.False(account.IsBlocked);
        account.EnsureNotBlocked();
    }

    [Theory]
    [InlineData("", "Sara")]
    [InlineData("01012345678", "")]
    public void Registration_requires_phone_and_name(string phone, string name)
        => Assert.ThrowsAny<DomainException>(() => Account.Register(phone, name, AccountType.Customer, "hash", Now));
}

public class WalletDomainServiceTests
{
    [Fact]
    public void Corrupt_ledger_that_would_produce_a_negative_balance_is_detected()
    {
        var entries = new[] { (LedgerEntryType.Debit, M(10m)) };

        Assert.ThrowsAny<DomainException>(() => WalletDomainService.CalculateBalance(entries));
    }

    [Fact]
    public void Empty_ledger_is_zero()
    {
        var balance = WalletDomainService.CalculateBalance(Array.Empty<(LedgerEntryType, PayLink.Shared.ValueObjects.Money)>());

        Assert.Equal(0m, balance.Available.Amount);
        Assert.Equal(0m, balance.Held.Amount);
    }
}
