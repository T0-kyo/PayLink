using PayLink.AccountsWallet.Application.Commands.RegisterAccount;
using PayLink.AccountsWallet.Application.Commands.TopUpWallet;
using PayLink.AccountsWallet.Domain.Entities;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.Shared.Exceptions;
using PayLink.UnitTests.Support;
using Xunit;
using static PayLink.UnitTests.AccountsWallet.TestData;

namespace PayLink.UnitTests.AccountsWallet;

public class RegisterAccountHandlerTests
{
    private readonly FakeAccountRepository _accounts = new();
    private readonly FakeWalletRepository _wallets = new();
    private readonly FakeDbContext _db = new();
    private readonly RegisterAccountHandler _handler;

    public RegisterAccountHandlerTests()
        => _handler = new RegisterAccountHandler(_accounts, _wallets, _db, Settings(), new FixedTimeProvider(new DateTimeOffset(Now)));

    [Fact]
    public async Task Registers_a_basic_account_with_an_empty_EGP_wallet_and_saves_once()
    {
        var id = await _handler.Handle(new RegisterAccountCommand("01012345678", "Sara", AccountType.Customer), default);

        Assert.Equal(id, _accounts.Items.Single().Id);
        Assert.Equal(id, _wallets.Items.Single().AccountId);
        Assert.Equal("EGP", _wallets.Items.Single().Currency);
        Assert.Equal(1, _db.SaveCount);
    }

    [Fact]
    public async Task Duplicate_phone_is_a_conflict()
    {
        await _handler.Handle(new RegisterAccountCommand("01012345678", "Sara", AccountType.Customer), default);

        await Assert.ThrowsAnyAsync<ConflictException>(
            () => _handler.Handle(new RegisterAccountCommand("01012345678", "Other", AccountType.Customer), default));
    }

    [Fact]
    public async Task Malformed_phone_is_rejected()
        => await Assert.ThrowsAnyAsync<DomainException>(
            () => _handler.Handle(new RegisterAccountCommand("abc", "Sara", AccountType.Customer), default));
}

public class TopUpWalletHandlerTests
{
    private readonly FakeAccountRepository _accounts = new();
    private readonly FakeWalletRepository _wallets = new();
    private readonly FakeTopUpRepository _topUps = new();
    private readonly FakeCardGateway _gateway = new();
    private readonly FakeDbContext _db = new();
    private readonly TopUpWalletHandler _handler;

    public TopUpWalletHandlerTests()
        => _handler = new TopUpWalletHandler(
            _wallets, _accounts, _topUps, _gateway, _db, Settings(), new FixedTimeProvider(new DateTimeOffset(Now)));

    private (Account Account, Wallet Wallet) SeedCustomer(bool blocked = false)
    {
        var account = Account.Register("01012345678", "Sara", AccountType.Customer, Now);
        if (blocked) account.Block("test");
        var wallet = Wallet.Create(account.Id, "EGP", Now);
        _accounts.Items.Add(account);
        _wallets.Items.Add(wallet);
        return (account, wallet);
    }

    private static TopUpWalletCommand Card(Guid walletId, decimal amount, string token = "tok_ok")
        => new(walletId, amount, TopUpMethod.Card, token, null, "key-1");

    [Fact]
    public async Task Successful_card_top_up_completes_and_credits_the_ledger_once()
    {
        var (_, wallet) = SeedCustomer();

        var result = await _handler.Handle(Card(wallet.Id, 250m), default);

        Assert.Equal(TopUpStatus.Completed, result.Status);
        Assert.Equal(250m, wallet.Available.Amount);
        Assert.Equal(LedgerEntryType.Credit, wallet.Entries.Single().Type);
        Assert.Equal(_topUps.Items.Single().LedgerReference, wallet.Entries.Single().Reference);
        Assert.Equal(1, _db.SaveCount);
    }

    [Fact]
    public async Task Declined_card_records_a_Failed_top_up_and_does_not_credit()
    {
        var (_, wallet) = SeedCustomer();

        var result = await _handler.Handle(Card(wallet.Id, 250m, "tok_declined"), default);

        Assert.Equal(TopUpStatus.Failed, result.Status);
        Assert.NotNull(result.FailureReason);
        Assert.Equal(0m, wallet.Available.Amount);
        Assert.Equal(0, wallet.Entries.Count);
        Assert.Equal(TopUpStatus.Failed, _topUps.Items.Single().Status);
        Assert.Equal(1, _db.SaveCount);
    }

    [Theory]
    [InlineData(4.99)]
    [InlineData(10000.01)]
    public async Task Amount_outside_the_configured_range_is_rejected_before_anything_happens(double amount)
    {
        var (_, wallet) = SeedCustomer();

        await Assert.ThrowsAnyAsync<DomainException>(() => _handler.Handle(Card(wallet.Id, (decimal)amount), default));

        Assert.Equal(0, _gateway.Calls);
        Assert.Equal(0, _db.SaveCount);
    }

    [Fact]
    public async Task Blocked_account_cannot_top_up()
    {
        var (_, wallet) = SeedCustomer(blocked: true);

        await Assert.ThrowsAnyAsync<DomainException>(() => _handler.Handle(Card(wallet.Id, 100m), default));
        Assert.Equal(0, _gateway.Calls);
    }

    [Fact]
    public async Task Card_top_up_without_a_token_is_rejected()
    {
        var (_, wallet) = SeedCustomer();

        await Assert.ThrowsAnyAsync<DomainException>(
            () => _handler.Handle(new TopUpWalletCommand(wallet.Id, 100m, TopUpMethod.Card, null, null, "k"), default));
    }

    [Fact]
    public async Task Agent_cash_top_up_by_an_agent_completes_without_calling_the_card_gateway()
    {
        var (_, wallet) = SeedCustomer();
        var agent = Account.Register("01199999999", "Agent Ali", AccountType.Agent, Now);
        _accounts.Items.Add(agent);

        var result = await _handler.Handle(
            new TopUpWalletCommand(wallet.Id, 100m, TopUpMethod.AgentCash, null, agent.Id, "k"), default);

        Assert.Equal(TopUpStatus.Completed, result.Status);
        Assert.Equal(100m, wallet.Available.Amount);
        Assert.Equal(agent.Id, _topUps.Items.Single().AgentId);
        Assert.Equal(0, _gateway.Calls);
    }

    [Fact]
    public async Task Agent_cash_top_up_by_a_non_agent_is_rejected()
    {
        var (customer, wallet) = SeedCustomer();

        await Assert.ThrowsAnyAsync<DomainException>(() => _handler.Handle(
            new TopUpWalletCommand(wallet.Id, 100m, TopUpMethod.AgentCash, null, customer.Id, "k"), default));
        Assert.Equal(0m, wallet.Available.Amount);
    }
}
