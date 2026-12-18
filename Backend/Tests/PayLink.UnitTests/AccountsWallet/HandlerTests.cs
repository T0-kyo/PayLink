using PayLink.AccountsWallet.Application.Commands.RegisterAccount;
using PayLink.AccountsWallet.Application.Commands.TopUpWallet;
using PayLink.AccountsWallet.Application.Services;
using PayLink.AccountsWallet.Domain.Entities;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Security;
using PayLink.Contracts.Wallet;
using PayLink.Shared.Exceptions;
using PayLink.UnitTests.Support;
using Xunit;
using static PayLink.UnitTests.AccountsWallet.TestData;

namespace PayLink.UnitTests.AccountsWallet;

public class RegisterAccountHandlerTests
{
    private readonly FakeAccountRepository _accounts = new();
    private readonly FakeWalletRepository _wallets = new();
    private readonly FakeOutbox _outbox = new();
    private readonly FakeDbContext _db = new();
    private readonly RegisterAccountHandler _handler;

    public RegisterAccountHandlerTests()
        => _handler = new RegisterAccountHandler(
            _accounts, _wallets, new FakePasswordHasher(), _outbox, _db, Settings(), new FixedTimeProvider(new DateTimeOffset(Now)));

    private static RegisterAccountCommand Cmd(string phone = "01012345678", string password = "S3cret-pass")
        => new(phone, "Sara", password, AccountType.Customer);

    [Fact]
    public async Task Registers_a_basic_account_with_an_empty_EGP_wallet_and_saves_once()
    {
        var id = await _handler.Handle(Cmd(), default);

        Assert.Equal(id, _accounts.Items.Single().Id);
        Assert.Equal(id, _wallets.Items.Single().AccountId);
        Assert.Equal("EGP", _wallets.Items.Single().Currency);
        Assert.Equal(1, _db.SaveCount);
    }

    [Fact]
    public async Task Password_is_stored_only_as_a_hash()
    {
        await _handler.Handle(Cmd(password: "S3cret-pass"), default);

        var stored = _accounts.Items.Single().PasswordHash;
        Assert.True(stored != "S3cret-pass");
    }

    [Fact]
    public async Task Too_short_password_is_rejected()
        => await Assert.ThrowsAnyAsync<DomainException>(() => _handler.Handle(Cmd(password: "short"), default));

    [Fact]
    public async Task OUTBOX_registration_enqueues_AccountRegisteredEvent_before_the_single_save()
    {
        var id = await _handler.Handle(Cmd(), default);

        var evt = _outbox.Of<AccountRegisteredEvent>().Single();
        Assert.Equal(id, evt.AccountId);
        Assert.Equal(_wallets.Items.Single().Id, evt.WalletId);
        Assert.Equal("01012345678", evt.Phone);
        Assert.Equal("Customer", evt.Role);
        Assert.Equal(1, _db.SaveCount);
    }

    [Fact]
    public async Task Duplicate_phone_is_a_conflict_and_publishes_nothing_more()
    {
        await _handler.Handle(Cmd(), default);

        await Assert.ThrowsAnyAsync<ConflictException>(() => _handler.Handle(Cmd(), default));
        Assert.Equal(1, _outbox.Events.Count);
    }

    [Fact]
    public async Task Malformed_phone_is_rejected()
        => await Assert.ThrowsAnyAsync<DomainException>(() => _handler.Handle(Cmd(phone: "abc"), default));
}

public class TopUpWalletHandlerTests
{
    private readonly FakeAccountRepository _accounts = new();
    private readonly FakeWalletRepository _wallets = new();
    private readonly FakeTopUpRepository _topUps = new();
    private readonly FakeCardGateway _gateway = new();
    private readonly FakeOutbox _outbox = new();
    private readonly FakeDbContext _db = new();

    private TopUpWalletHandler HandlerFor(FakeCurrentUser user)
        => new(_wallets, _accounts, _topUps, _gateway, new AccessGuard(user), _outbox, _db,
            Settings(), new FixedTimeProvider(new DateTimeOffset(Now)));

    private (Account Account, Wallet Wallet) SeedCustomer(bool blocked = false)
    {
        var account = Account.Register("01012345678", "Sara", AccountType.Customer, "hash", Now);
        if (blocked) account.Block("test");
        var wallet = Wallet.Create(account.Id, "EGP", Now);
        _accounts.Items.Add(account);
        _wallets.Items.Add(wallet);
        return (account, wallet);
    }

    private static FakeCurrentUser Owner(Account a, Wallet w)
        => FakeCurrentUser.As(PayLinkRoles.Customer, a.Id, w.Id);

    private static TopUpWalletCommand Card(Guid walletId, decimal amount, string token = "tok_ok")
        => new(walletId, amount, TopUpMethod.Card, token, "key-1");

    [Fact]
    public async Task Successful_card_top_up_completes_and_credits_the_ledger_once()
    {
        var (account, wallet) = SeedCustomer();

        var result = await HandlerFor(Owner(account, wallet)).Handle(Card(wallet.Id, 250m), default);

        Assert.Equal(TopUpStatus.Completed, result.Status);
        Assert.Equal(250m, wallet.Available.Amount);
        Assert.Equal(LedgerEntryType.Credit, wallet.Entries.Single().Type);
        Assert.Equal(_topUps.Items.Single().LedgerReference, wallet.Entries.Single().Reference);
        Assert.Equal(1, _db.SaveCount);
    }

    [Fact]
    public async Task OUTBOX_completed_top_up_enqueues_WalletToppedUpEvent()
    {
        var (account, wallet) = SeedCustomer();

        await HandlerFor(Owner(account, wallet)).Handle(Card(wallet.Id, 250m), default);

        var evt = _outbox.Of<WalletToppedUpEvent>().Single();
        Assert.Equal(wallet.Id, evt.WalletId);
        Assert.Equal(account.Id, evt.AccountId);
        Assert.Equal(account.Phone, evt.Phone);
        Assert.Equal(250m, evt.Amount.Amount);
        Assert.Equal(0, _outbox.Of<TopUpFailedEvent>().Count());
    }

    [Fact]
    public async Task Declined_card_records_a_Failed_top_up_does_not_credit_and_enqueues_TopUpFailedEvent()
    {
        var (account, wallet) = SeedCustomer();

        var result = await HandlerFor(Owner(account, wallet)).Handle(Card(wallet.Id, 250m, "tok_declined"), default);

        Assert.Equal(TopUpStatus.Failed, result.Status);
        Assert.NotNull(result.FailureReason);
        Assert.Equal(0m, wallet.Available.Amount);
        Assert.Equal(0, wallet.Entries.Count);
        Assert.Equal(1, _outbox.Of<TopUpFailedEvent>().Count());
        Assert.Equal(0, _outbox.Of<WalletToppedUpEvent>().Count());
        Assert.Equal(1, _db.SaveCount);
    }

    [Theory]
    [InlineData(4.99)]
    [InlineData(10000.01)]
    public async Task Amount_outside_the_configured_range_is_rejected_before_anything_happens(double amount)
    {
        var (account, wallet) = SeedCustomer();

        await Assert.ThrowsAnyAsync<DomainException>(
            () => HandlerFor(Owner(account, wallet)).Handle(Card(wallet.Id, (decimal)amount), default));

        Assert.Equal(0, _gateway.Calls);
        Assert.Equal(0, _db.SaveCount);
        Assert.Equal(0, _outbox.Events.Count);
    }

    [Fact]
    public async Task Blocked_account_cannot_top_up()
    {
        var (account, wallet) = SeedCustomer(blocked: true);

        await Assert.ThrowsAnyAsync<DomainException>(
            () => HandlerFor(Owner(account, wallet)).Handle(Card(wallet.Id, 100m), default));
        Assert.Equal(0, _gateway.Calls);
    }

    [Fact]
    public async Task Card_top_up_without_a_token_is_rejected()
    {
        var (account, wallet) = SeedCustomer();

        await Assert.ThrowsAnyAsync<DomainException>(() => HandlerFor(Owner(account, wallet)).Handle(
            new TopUpWalletCommand(wallet.Id, 100m, TopUpMethod.Card, null, "k"), default));
    }

    // ---------------- AUTHORIZATION ----------------

    [Fact]
    public async Task AUTHZ_anonymous_caller_gets_401()
    {
        var (_, wallet) = SeedCustomer();

        await Assert.ThrowsAnyAsync<UnauthorizedException>(
            () => HandlerFor(FakeCurrentUser.Anonymous()).Handle(Card(wallet.Id, 100m), default));
        Assert.Equal(0, _gateway.Calls);
    }

    [Fact]
    public async Task AUTHZ_customer_cannot_top_up_someone_elses_wallet_by_card()
    {
        var (_, wallet) = SeedCustomer();
        var stranger = FakeCurrentUser.As(PayLinkRoles.Customer);

        await Assert.ThrowsAnyAsync<ForbiddenException>(() => HandlerFor(stranger).Handle(Card(wallet.Id, 100m), default));

        Assert.Equal(0m, wallet.Available.Amount);
        Assert.Equal(0, _gateway.Calls);
    }

    [Fact]
    public async Task AUTHZ_staff_cannot_card_top_up_a_customer_wallet()
    {
        var (_, wallet) = SeedCustomer();

        await Assert.ThrowsAnyAsync<ForbiddenException>(
            () => HandlerFor(FakeCurrentUser.As(PayLinkRoles.Admin)).Handle(Card(wallet.Id, 100m), default));
    }

    [Fact]
    public async Task AUTHZ_agent_cash_top_up_uses_the_agent_from_the_token_and_skips_the_card_gateway()
    {
        var (_, wallet) = SeedCustomer();
        var agent = Account.Register("01199999999", "Agent Ali", AccountType.Agent, "hash", Now);
        _accounts.Items.Add(agent);
        var caller = FakeCurrentUser.As(PayLinkRoles.Agent, agent.Id);

        var result = await HandlerFor(caller).Handle(
            new TopUpWalletCommand(wallet.Id, 100m, TopUpMethod.AgentCash, null, "k"), default);

        Assert.Equal(TopUpStatus.Completed, result.Status);
        Assert.Equal(100m, wallet.Available.Amount);
        Assert.Equal(agent.Id, _topUps.Items.Single().AgentId);
        Assert.Equal(0, _gateway.Calls);
    }

    [Fact]
    public async Task AUTHZ_customer_cannot_use_the_agent_cash_path()
    {
        var (account, wallet) = SeedCustomer();

        await Assert.ThrowsAnyAsync<ForbiddenException>(() => HandlerFor(Owner(account, wallet)).Handle(
            new TopUpWalletCommand(wallet.Id, 100m, TopUpMethod.AgentCash, null, "k"), default));
        Assert.Equal(0m, wallet.Available.Amount);
    }

    [Fact]
    public async Task AUTHZ_a_blocked_agent_with_a_still_valid_token_is_refused()
    {
        var (_, wallet) = SeedCustomer();
        var agent = Account.Register("01199999999", "Agent Ali", AccountType.Agent, "hash", Now);
        agent.Block("fraud review");
        _accounts.Items.Add(agent);

        await Assert.ThrowsAnyAsync<DomainException>(() => HandlerFor(FakeCurrentUser.As(PayLinkRoles.Agent, agent.Id)).Handle(
            new TopUpWalletCommand(wallet.Id, 100m, TopUpMethod.AgentCash, null, "k"), default));
        Assert.Equal(0m, wallet.Available.Amount);
    }
}
