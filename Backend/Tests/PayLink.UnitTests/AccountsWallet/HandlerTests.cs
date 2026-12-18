using Microsoft.Extensions.Logging.Abstractions;
using PayLink.AccountsWallet.Application.Commands.BlockAccount;
using PayLink.AccountsWallet.Application.Commands.DebitWallet;
using PayLink.AccountsWallet.Application.Commands.HoldFunds;
using PayLink.AccountsWallet.Application.Commands.RegisterAccount;
using PayLink.AccountsWallet.Application.Commands.ReleaseFunds;
using PayLink.AccountsWallet.Application.Commands.TopUpWallet;
using PayLink.AccountsWallet.Application.Commands.UnblockAccount;
using PayLink.AccountsWallet.Application.Commands.UpgradeVerification;
using PayLink.AccountsWallet.Application.EventHandlers;
using PayLink.AccountsWallet.Application.Queries.GetAccount;
using PayLink.AccountsWallet.Application.Queries.GetTransactionHistory;
using PayLink.AccountsWallet.Application.Queries.GetWalletBalance;
using PayLink.AccountsWallet.Application.Services;
using PayLink.AccountsWallet.Domain.Entities;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.AccountsWallet.Domain.Exceptions;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Payments;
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
        Assert.Single(_outbox.Events);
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
        Assert.Empty(_outbox.Of<TopUpFailedEvent>());
    }

    [Fact]
    public async Task Declined_card_records_a_Failed_top_up_does_not_credit_and_enqueues_TopUpFailedEvent()
    {
        var (account, wallet) = SeedCustomer();

        var result = await HandlerFor(Owner(account, wallet)).Handle(Card(wallet.Id, 250m, "tok_declined"), default);

        Assert.Equal(TopUpStatus.Failed, result.Status);
        Assert.NotNull(result.FailureReason);
        Assert.Equal(0m, wallet.Available.Amount);
        Assert.Empty(wallet.Entries);
        Assert.Single(_outbox.Of<TopUpFailedEvent>());
        Assert.Empty(_outbox.Of<WalletToppedUpEvent>());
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
        Assert.Empty(_outbox.Events);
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

    [Fact]
    public void Idempotency_key_is_scoped_per_wallet()
    {
        var w1 = Guid.NewGuid();
        var w2 = Guid.NewGuid();
        var cmd1 = new TopUpWalletCommand(w1, 100m, TopUpMethod.Card, "tok_ok", "req-1");
        var cmd2 = new TopUpWalletCommand(w2, 100m, TopUpMethod.Card, "tok_ok", "req-1");

        Assert.NotEqual(cmd1.IdempotencyKey, cmd2.IdempotencyKey);
        Assert.True(cmd1.IdempotencyKey.Length <= 100);
    }
}

public class AccountLifecycleHandlerTests
{
    private readonly FakeAccountRepository _accounts = new();
    private readonly FakeOutbox _outbox = new();
    private readonly FakeDbContext _db = new();
    private readonly FixedTimeProvider _clock = new(new DateTimeOffset(Now));

    private Account SeedAccount(bool blocked = false)
    {
        var account = Account.Register("01012345678", "Sara", AccountType.Customer, "hash", Now);
        if (blocked) account.Block("initial", Now);
        _accounts.Items.Add(account);
        return account;
    }

    [Fact]
    public async Task Block_sets_reason_timestamp_enqueues_event_and_saves_once()
    {
        var account = SeedAccount();
        var handler = new BlockAccountHandler(_accounts, _outbox, _db, _clock);

        await handler.Handle(new BlockAccountCommand(account.Id, "Velocity abuse"), default);

        Assert.True(account.IsBlocked);
        Assert.Equal("Velocity abuse", account.BlockReason);
        Assert.Equal(Now, account.BlockedAt);
        var evt = Assert.Single(_outbox.Of<AccountBlockedEvent>());
        Assert.Equal(account.Id, evt.AccountId);
        Assert.Equal(1, _db.SaveCount);
    }

    [Fact]
    public async Task Block_missing_account_throws_not_found()
    {
        var handler = new BlockAccountHandler(_accounts, _outbox, _db, _clock);

        await Assert.ThrowsAsync<AccountNotFoundException>(
            () => handler.Handle(new BlockAccountCommand(Guid.NewGuid(), "reason"), default));
    }

    [Fact]
    public async Task Unblock_clears_block_and_only_publishes_when_previously_blocked()
    {
        var account = SeedAccount(blocked: true);
        var handler = new UnblockAccountHandler(_accounts, _outbox, _db, _clock);

        await handler.Handle(new UnblockAccountCommand(account.Id), default);
        await handler.Handle(new UnblockAccountCommand(account.Id), default);

        Assert.False(account.IsBlocked);
        Assert.Null(account.BlockReason);
        Assert.Single(_outbox.Of<AccountUnblockedEvent>());
        Assert.Equal(2, _db.SaveCount);
    }

    [Fact]
    public async Task UpgradeVerification_upgrades_once_and_publishes_AccountVerifiedEvent()
    {
        var account = SeedAccount();
        var handler = new UpgradeVerificationHandler(_accounts, _outbox, _db, _clock);

        await handler.Handle(new UpgradeVerificationCommand(account.Id), default);
        await handler.Handle(new UpgradeVerificationCommand(account.Id), default);

        Assert.Equal(VerificationLevel.Verified, account.VerificationLevel);
        Assert.Equal(Now, account.VerifiedAt);
        Assert.Single(_outbox.Of<AccountVerifiedEvent>());
    }
}

public class WalletCommandAndRefundHandlerTests
{
    private readonly FakeAccountRepository _accounts = new();
    private readonly FakeWalletRepository _wallets = new();
    private readonly FakeDbContext _db = new();
    private readonly FixedTimeProvider _clock = new(new DateTimeOffset(Now));

    private WalletService CreateWalletService() => new(_wallets, _accounts, _clock);

    private (Account Account, Wallet Wallet) SeedWallet(decimal balance, bool blocked = false)
    {
        var account = Account.Register("01012345678", "Sara", AccountType.Customer, "hash", Now);
        if (blocked) account.Block("review", Now);
        var wallet = Wallet.Create(account.Id, "EGP", Now);
        if (balance > 0m) wallet.Credit(M(balance), "topup:seed", Now);
        _accounts.Items.Add(account);
        _wallets.Items.Add(wallet);
        return (account, wallet);
    }

    [Fact]
    public async Task Hold_Debit_and_Release_handlers_delegate_and_save_once()
    {
        var (_, wallet) = SeedWallet(500m);
        var service = CreateWalletService();

        await new HoldFundsHandler(service, _db).Handle(new HoldFundsCommand(wallet.Id, M(200m), "p-1"), default);
        Assert.Equal(300m, wallet.Available.Amount);
        Assert.Equal(200m, wallet.Held.Amount);

        await new DebitWalletHandler(service, _db).Handle(new DebitWalletCommand(wallet.Id, M(200m), "p-1"), default);
        Assert.Equal(300m, wallet.Available.Amount);
        Assert.Equal(0m, wallet.Held.Amount);

        await new HoldFundsHandler(service, _db).Handle(new HoldFundsCommand(wallet.Id, M(100m), "p-2"), default);
        await new ReleaseFundsHandler(service, _db).Handle(new ReleaseFundsCommand(wallet.Id, M(100m), "p-2"), default);
        Assert.Equal(300m, wallet.Available.Amount);
        Assert.Equal(0m, wallet.Held.Amount);
        Assert.Equal(4, _db.SaveCount);
    }

    [Fact]
    public async Task FR27_RefundApprovedEvent_credits_principal_idempotently_even_if_blocked()
    {
        var (account, wallet) = SeedWallet(100m, blocked: true);
        var paymentId = Guid.NewGuid();
        var evt = new RefundApprovedEvent(Guid.NewGuid(), paymentId, account.Id, 350m, DateTimeOffset.UtcNow);
        var handler = new RefundApprovedEventHandler(_wallets, _db, _clock, NullLogger<RefundApprovedEventHandler>.Instance);

        await handler.Handle(evt, default);
        await handler.Handle(evt, default); // duplicate Outbox delivery

        Assert.Equal(450m, wallet.Available.Amount);
        Assert.Equal(1, _db.SaveCount);
        Assert.Contains(wallet.Entries, e => e.Type == LedgerEntryType.Credit && e.Reference == $"refund:{paymentId}");
    }

    [Fact]
    public async Task AccountLookupService_returns_summary_with_role_and_wallet()
    {
        var (account, wallet) = SeedWallet(0m);
        var agent = Account.Register("01122223333", "Agent", AccountType.Agent, "hash", Now);
        var agentWallet = Wallet.Create(agent.Id, "EGP", Now);
        _accounts.Items.Add(agent);
        _wallets.Items.Add(agentWallet);

        var lookup = new AccountLookupService(_accounts, _wallets);
        var summary = await lookup.GetByIdAsync(agent.Id);

        Assert.NotNull(summary);
        Assert.Equal(agent.Id, summary.AccountId);
        Assert.Equal(agentWallet.Id, summary.WalletId);
        Assert.Equal(PayLinkRoles.Agent, summary.Role);
        Assert.Null(await lookup.GetByIdAsync(Guid.NewGuid()));
    }
}

public class AccountsWalletQueryHandlerTests
{
    [Fact]
    public async Task GetAccount_GetWalletBalance_and_GetTransactionHistory_return_projected_data()
    {
        var account = Account.Register("01012345678", "Sara", AccountType.Customer, "hash", Now);
        var wallet = Wallet.Create(account.Id, "EGP", Now);
        wallet.Credit(M(500m), "topup:1", Now);
        wallet.Hold(M(120m), "pay:1", Now.AddMinutes(1));
        wallet.Credit(M(80m), "topup:2", Now.AddMinutes(2));

        var db = new FakeDbContext()
            .RegisterSet(new List<Account> { account })
            .RegisterSet(new List<Wallet> { wallet })
            .RegisterSet(wallet.Entries.ToList());

        var guard = new AccessGuard(FakeCurrentUser.As(PayLinkRoles.Customer, account.Id, wallet.Id));

        var accountDto = await new GetAccountHandler(db, guard).Handle(new GetAccountQuery(account.Id), default);
        Assert.Equal(account.Id, accountDto.Id);
        Assert.Equal(wallet.Id, accountDto.WalletId);
        Assert.Equal(VerificationLevel.Basic, accountDto.VerificationLevel);

        var balanceDto = await new GetWalletBalanceHandler(db, guard).Handle(new GetWalletBalanceQuery(wallet.Id), default);
        Assert.Equal(460m, balanceDto.Available);
        Assert.Equal(120m, balanceDto.Held);
        Assert.Equal("EGP", balanceDto.Currency);

        var page1 = await new GetTransactionHistoryHandler(db, Settings(), guard)
            .Handle(new GetTransactionHistoryQuery(wallet.Id, 1, 2), default);
        Assert.Equal(3, page1.TotalCount);
        Assert.Equal(2, page1.Items.Count);
        Assert.Equal("topup:2", page1.Items[0].Reference); // newest first
    }

    [Fact]
    public async Task Query_handlers_throw_not_found_for_missing_entities()
    {
        var db = new FakeDbContext()
            .RegisterSet(new List<Account>())
            .RegisterSet(new List<Wallet>())
            .RegisterSet(new List<LedgerEntry>());
        var guard = new AccessGuard(FakeCurrentUser.As(PayLinkRoles.Admin));

        await Assert.ThrowsAsync<NotFoundException>(
            () => new GetAccountHandler(db, guard).Handle(new GetAccountQuery(Guid.NewGuid()), default));
        await Assert.ThrowsAsync<WalletNotFoundException>(
            () => new GetWalletBalanceHandler(db, guard).Handle(new GetWalletBalanceQuery(Guid.NewGuid()), default));
        await Assert.ThrowsAsync<WalletNotFoundException>(
            () => new GetTransactionHistoryHandler(db, Settings(), guard).Handle(new GetTransactionHistoryQuery(Guid.NewGuid(), 1, 10), default));
    }
}
