using PayLink.AccountsWallet.Domain.Entities;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.AccountsWallet.Domain.Exceptions;
using PayLink.Shared.Exceptions;
using Xunit;
using static PayLink.UnitTests.AccountsWallet.TestData;

namespace PayLink.UnitTests.AccountsWallet;

public class WalletTests
{
    private static Wallet FundedWallet(decimal balance)
    {
        var wallet = Wallet.Create(Guid.NewGuid(), "EGP", Now);
        wallet.Credit(M(balance), "topup:seed", Now);
        return wallet;
    }

    [Fact]
    public void New_wallet_has_zero_balances()
    {
        var wallet = Wallet.Create(Guid.NewGuid(), "egp", Now);

        Assert.Equal(0m, wallet.Available.Amount);
        Assert.Equal(0m, wallet.Held.Amount);
        Assert.Equal("EGP", wallet.Currency);
    }

    [Fact]
    public void Credit_increases_available_and_writes_a_ledger_entry()
    {
        var wallet = FundedWallet(500m);

        Assert.Equal(500m, wallet.Available.Amount);
        Assert.Equal(1, wallet.Entries.Count);
        Assert.Equal(LedgerEntryType.Credit, wallet.Entries.Single().Type);
    }

    [Fact]
    public void Hold_moves_money_from_available_to_held()
    {
        var wallet = FundedWallet(1000m);

        wallet.Hold(M(352.50m), "payment:1", Now);

        Assert.Equal(647.50m, wallet.Available.Amount);
        Assert.Equal(352.50m, wallet.Held.Amount);
    }

    [Fact]
    public void Brief_example_hold_then_debit_charges_the_customer_once()
    {
        var wallet = FundedWallet(1000m);

        wallet.Hold(M(352.50m), "payment:1", Now);
        wallet.Debit(M(352.50m), "payment:1", Now);

        Assert.Equal(647.50m, wallet.Available.Amount);
        Assert.Equal(0m, wallet.Held.Amount);
    }

    [Fact]
    public void Release_returns_the_held_money()
    {
        var wallet = FundedWallet(1000m);
        wallet.Hold(M(352.50m), "payment:1", Now);

        wallet.Release(M(352.50m), "payment:1", Now);

        Assert.Equal(1000m, wallet.Available.Amount);
        Assert.Equal(0m, wallet.Held.Amount);
    }

    [Fact]
    public void Hold_more_than_available_is_rejected_and_changes_nothing()
    {
        var wallet = FundedWallet(100m);
        var versionBefore = wallet.Version;

        Assert.ThrowsAny<InsufficientFundsException>(() => wallet.Hold(M(100.01m), "payment:1", Now));

        Assert.Equal(100m, wallet.Available.Amount);
        Assert.Equal(0m, wallet.Held.Amount);
        Assert.Equal(1, wallet.Entries.Count);
        Assert.Equal(versionBefore, wallet.Version);
    }

    [Fact]
    public void Hold_of_exactly_the_available_balance_is_allowed_and_never_goes_negative()
    {
        var wallet = FundedWallet(100m);

        wallet.Hold(M(100m), "payment:1", Now);

        Assert.Equal(0m, wallet.Available.Amount);
        Assert.Equal(100m, wallet.Held.Amount);
    }

    [Fact]
    public void Hard_case_4_balance_covers_only_one_of_two_payments()
    {
        var wallet = FundedWallet(400m);

        wallet.Hold(M(352.50m), "payment:A", Now);
        Assert.ThrowsAny<InsufficientFundsException>(() => wallet.Hold(M(352.50m), "payment:B", Now));

        Assert.Equal(47.50m, wallet.Available.Amount);
        Assert.Equal(352.50m, wallet.Held.Amount);
    }

    [Fact]
    public void Same_hold_reference_twice_is_a_conflict_not_a_double_hold()
    {
        var wallet = FundedWallet(1000m);
        wallet.Hold(M(100m), "payment:1", Now);

        Assert.ThrowsAny<ConflictException>(() => wallet.Hold(M(100m), "payment:1", Now));

        Assert.Equal(100m, wallet.Held.Amount);
    }

    [Fact]
    public void Debit_without_a_hold_is_rejected()
    {
        var wallet = FundedWallet(1000m);

        Assert.ThrowsAny<DomainException>(() => wallet.Debit(M(10m), "payment:none", Now));
        Assert.Equal(1000m, wallet.Available.Amount);
    }

    [Fact]
    public void Debit_or_release_must_match_the_held_amount_exactly()
    {
        var wallet = FundedWallet(1000m);
        wallet.Hold(M(100m), "payment:1", Now);

        Assert.ThrowsAny<DomainException>(() => wallet.Debit(M(99.99m), "payment:1", Now));
        Assert.ThrowsAny<DomainException>(() => wallet.Release(M(100.01m), "payment:1", Now));
        Assert.Equal(100m, wallet.Held.Amount);
    }

    [Fact]
    public void Debit_twice_is_a_conflict()
    {
        var wallet = FundedWallet(1000m);
        wallet.Hold(M(100m), "payment:1", Now);
        wallet.Debit(M(100m), "payment:1", Now);

        Assert.ThrowsAny<ConflictException>(() => wallet.Debit(M(100m), "payment:1", Now));
    }

    [Fact]
    public void A_debited_hold_cannot_also_be_released()
    {
        var wallet = FundedWallet(1000m);
        wallet.Hold(M(100m), "payment:1", Now);
        wallet.Debit(M(100m), "payment:1", Now);

        Assert.ThrowsAny<DomainException>(() => wallet.Release(M(100m), "payment:1", Now));
        Assert.Equal(900m, wallet.Available.Amount);
    }

    [Fact]
    public void Commission_credit_increases_available_and_is_typed_Commission()
    {
        var wallet = Wallet.Create(Guid.NewGuid(), "EGP", Now);

        wallet.CreditCommission(M(1.00m), "commission:p1", Now);

        Assert.Equal(1.00m, wallet.Available.Amount);
        Assert.Equal(LedgerEntryType.Commission, wallet.Entries.Single().Type);
    }

    [Fact]
    public void Zero_amount_and_blank_reference_are_rejected()
    {
        var wallet = FundedWallet(100m);

        Assert.ThrowsAny<DomainException>(() => wallet.Credit(M(0m), "ref", Now));
        Assert.ThrowsAny<DomainException>(() => wallet.Hold(M(10m), " ", Now));
    }

    [Fact]
    public void Every_ledger_append_bumps_the_concurrency_version()
    {
        var wallet = Wallet.Create(Guid.NewGuid(), "EGP", Now);
        Assert.Equal(0L, wallet.Version);

        wallet.Credit(M(100m), "a", Now);
        wallet.Hold(M(10m), "b", Now);
        wallet.Release(M(10m), "b", Now);

        Assert.Equal(3L, wallet.Version);
    }

    [Fact]
    public void Balance_is_always_the_sum_of_the_ledger()
    {
        var wallet = FundedWallet(1000m);
        wallet.Hold(M(100m), "p1", Now);
        wallet.Hold(M(50m), "p2", Now);
        wallet.Debit(M(100m), "p1", Now);
        wallet.Release(M(50m), "p2", Now);
        wallet.CreditCommission(M(2m), "c1", Now);

        Assert.Equal(902m, wallet.Available.Amount); // 1000 - 100 (charged) + 2
        Assert.Equal(0m, wallet.Held.Amount);
    }
}
