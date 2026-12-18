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
        Assert.Equal(7, account.Id.Version);
    }

    [Fact]
    public void FR2_upgrade_makes_the_account_Verified_and_is_idempotent()
    {
        var account = Account.Register("01012345678", "Sara", AccountType.Customer, "hash", Now);

        account.UpgradeToVerified(Now);
        account.UpgradeToVerified(Now.AddHours(1));

        Assert.Equal(VerificationLevel.Verified, account.VerificationLevel);
        Assert.Equal(Now, account.VerifiedAt);
    }

    [Fact]
    public void FR21_block_needs_a_reason_and_blocks_money_movement()
    {
        var account = Account.Register("01012345678", "Sara", AccountType.Customer, "hash", Now);

        Assert.ThrowsAny<DomainException>(() => account.Block(" "));

        account.Block("Suspicious activity", Now);
        Assert.True(account.IsBlocked);
        Assert.Equal(Now, account.BlockedAt);
        Assert.ThrowsAny<AccountBlockedException>(() => account.EnsureNotBlocked());
        Assert.ThrowsAny<AccountBlockedException>(() => account.Block("Already blocked", Now));

        account.Unblock(Now.AddMinutes(5));
        account.Unblock(Now.AddMinutes(10));
        Assert.False(account.IsBlocked);
        Assert.Null(account.BlockedAt);
        Assert.Null(account.BlockReason);
        account.EnsureNotBlocked();
    }

    [Fact]
    public void Registration_rejects_invalid_account_type()
        => Assert.ThrowsAny<DomainException>(() => Account.Register("01012345678", "Sara", (AccountType)99, "hash", Now));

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

public class TopUpTests
{
    [Fact]
    public void TopUp_starts_pending_and_rejects_non_positive_amount()
    {
        var walletId = Guid.NewGuid();
        Assert.ThrowsAny<DomainException>(() => TopUp.Create(walletId, M(0m), TopUpMethod.Card, null, Now));

        var topUp = TopUp.Create(walletId, M(100m), TopUpMethod.Card, null, Now);
        Assert.Equal(TopUpStatus.Pending, topUp.Status);
        Assert.Equal($"topup:{topUp.Id}", topUp.LedgerReference);
        Assert.Equal(7, topUp.Id.Version);
    }

    [Fact]
    public void TopUp_lifecycle_is_final_after_Complete_or_Fail()
    {
        var completed = TopUp.Create(Guid.NewGuid(), M(50m), TopUpMethod.AgentCash, Guid.NewGuid(), Now);
        completed.Complete(Now.AddSeconds(1));
        Assert.Equal(TopUpStatus.Completed, completed.Status);
        Assert.Equal(Now.AddSeconds(1), completed.CompletedAt);
        Assert.ThrowsAny<DomainException>(() => completed.Fail("late", Now));

        var failed = TopUp.Create(Guid.NewGuid(), M(50m), TopUpMethod.Card, null, Now);
        failed.Fail("declined", Now.AddSeconds(2));
        Assert.Equal(TopUpStatus.Failed, failed.Status);
        Assert.Equal("declined", failed.FailureReason);
        Assert.ThrowsAny<DomainException>(() => failed.Complete(Now));
    }
}
