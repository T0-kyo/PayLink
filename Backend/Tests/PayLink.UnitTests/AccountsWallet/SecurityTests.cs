using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PayLink.AccountsWallet;
using PayLink.AccountsWallet.Application.Commands.BlockAccount;
using PayLink.AccountsWallet.Application.Commands.Login;
using PayLink.AccountsWallet.Application.Commands.RegisterAccount;
using PayLink.AccountsWallet.Application.Commands.TopUpWallet;
using PayLink.AccountsWallet.Application.Commands.UnblockAccount;
using PayLink.AccountsWallet.Application.Commands.UpgradeVerification;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.AccountsWallet.Application.Queries.GetAccount;
using PayLink.AccountsWallet.Application.Queries.GetTransactionHistory;
using PayLink.AccountsWallet.Application.Queries.GetWalletBalance;
using PayLink.AccountsWallet.Application.Services;
using PayLink.AccountsWallet.Domain.Entities;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.AccountsWallet.Infrastructure.Adapters;
using PayLink.Contracts.Data;
using PayLink.Contracts.Outbox;
using PayLink.Contracts.Security;
using PayLink.FeesCommissions;
using PayLink.FeesCommissions.Application.Commands.CreateFeeRule;
using PayLink.FeesCommissions.Application.Commands.UpdateFeeRule;
using PayLink.FeesCommissions.Application.DTOs;
using PayLink.FeesCommissions.Application.Ports;
using PayLink.FeesCommissions.Application.Queries.CalculateFee;
using PayLink.FeesCommissions.Application.Queries.GetCommissions;
using PayLink.FeesCommissions.Application.Queries.GetFeeRules;
using PayLink.FeesCommissions.Domain.Entities;
using PayLink.FeesCommissions.Domain.Enums;
using PayLink.FeesCommissions.Domain.ValueObjects;
using PayLink.Shared.Exceptions;
using PayLink.UnitTests.FeesCommissions;
using PayLink.UnitTests.Support;
using Xunit;
using static PayLink.UnitTests.AccountsWallet.TestData;

namespace PayLink.UnitTests.AccountsWallet;

/// <summary>AUTHENTICATION: login handler and password hashing.</summary>
public class LoginHandlerTests
{
    private readonly FakeAccountRepository _accounts = new();
    private readonly FakeWalletRepository _wallets = new();
    private readonly FakeTokenIssuer _issuer = new();
    private readonly LoginHandler _handler;

    public LoginHandlerTests() => _handler = new LoginHandler(_accounts, _wallets, new FakePasswordHasher(), _issuer);

    private (Account Account, Wallet Wallet) Seed(AccountType type = AccountType.Customer, bool blocked = false)
    {
        var account = Account.Register("01012345678", "Sara", type, new FakePasswordHasher().Hash("S3cret-pass"), Now);
        if (blocked) account.Block("test");
        var wallet = Wallet.Create(account.Id, "EGP", Now);
        _accounts.Items.Add(account);
        _wallets.Items.Add(wallet);
        return (account, wallet);
    }

    [Fact]
    public async Task Valid_credentials_return_a_Bearer_token_issued_for_the_right_subject_role_and_wallet()
    {
        var (account, wallet) = Seed(AccountType.Agent);

        var result = await _handler.Handle(new LoginCommand("01012345678", "S3cret-pass"), default);

        Assert.Equal("Bearer", result.TokenType);
        Assert.Equal("token-for-" + account.Id, result.AccessToken);
        Assert.Equal((account.Id, PayLinkRoles.Agent, wallet.Id), _issuer.LastIssued!.Value);
    }

    [Fact]
    public async Task Wrong_password_is_401_and_issues_no_token()
    {
        Seed();

        await Assert.ThrowsAnyAsync<UnauthorizedException>(
            () => _handler.Handle(new LoginCommand("01012345678", "wrong-pass"), default));
        Assert.True(_issuer.LastIssued is null);
    }

    [Fact]
    public async Task Unknown_phone_gives_the_same_401_message_as_a_wrong_password()
    {
        Seed();

        var unknown = await Assert.ThrowsAnyAsync<UnauthorizedException>(
            () => _handler.Handle(new LoginCommand("01099999999", "S3cret-pass"), default));
        var wrong = await Assert.ThrowsAnyAsync<UnauthorizedException>(
            () => _handler.Handle(new LoginCommand("01012345678", "nope"), default));

        Assert.Equal(wrong.Message, unknown.Message); // no account enumeration
    }

    [Fact]
    public async Task Blocked_account_cannot_log_in_even_with_the_right_password()
    {
        Seed(blocked: true);

        await Assert.ThrowsAnyAsync<ForbiddenException>(
            () => _handler.Handle(new LoginCommand("01012345678", "S3cret-pass"), default));
        Assert.True(_issuer.LastIssued is null);
    }

    [Fact]
    public async Task Staff_roles_are_carried_into_the_token()
    {
        var (account, wallet) = Seed(AccountType.Admin);

        await _handler.Handle(new LoginCommand("01012345678", "S3cret-pass"), default);

        Assert.Equal((account.Id, PayLinkRoles.Admin, wallet.Id), _issuer.LastIssued!.Value);
    }
}

public class Pbkdf2PasswordHasherTests
{
    private readonly Pbkdf2PasswordHasher _hasher = new(Settings());

    [Fact]
    public void Hash_verifies_and_is_not_the_plain_password()
    {
        var hash = _hasher.Hash("S3cret-pass");

        Assert.True(_hasher.Verify("S3cret-pass", hash));
        Assert.True(!hash.Contains("S3cret-pass"));
    }

    [Fact]
    public void Wrong_password_does_not_verify()
        => Assert.False(_hasher.Verify("other-pass", _hasher.Hash("S3cret-pass")));

    [Fact]
    public void Same_password_hashes_differently_every_time_because_of_the_salt()
        => Assert.True(_hasher.Hash("S3cret-pass") != _hasher.Hash("S3cret-pass"));

    [Fact]
    public void Hash_keeps_its_own_iteration_count_so_raising_the_setting_never_locks_users_out()
    {
        var old = new Pbkdf2PasswordHasher(Settings()).Hash("S3cret-pass");
        var stronger = new Pbkdf2PasswordHasher(Microsoft.Extensions.Options.Options.Create(
            new PayLink.AccountsWallet.Application.Settings.AccountsWalletSettings { PasswordHashIterations = 200_000 }));

        Assert.True(stronger.Verify("S3cret-pass", old));
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("v1.100000.@@@.@@@")]
    [InlineData("v2.100000.AAAA.AAAA")]
    public void Corrupt_or_unknown_stored_hashes_never_verify_and_never_throw(string stored)
        => Assert.False(_hasher.Verify("S3cret-pass", stored));
}

/// <summary>AUTHORIZATION: resource ownership rules.</summary>
public class AccessGuardTests
{
    private static readonly Guid WalletId = Guid.NewGuid();
    private static readonly Guid AccountId = Guid.NewGuid();

    private static AccessGuard Guard(FakeCurrentUser user) => new(user);

    [Fact]
    public void Owner_can_read_their_wallet_and_account()
    {
        var guard = Guard(FakeCurrentUser.As(PayLinkRoles.Customer, AccountId, WalletId));

        guard.EnsureCanReadWallet(WalletId);
        guard.EnsureCanReadAccount(AccountId);
    }

    [Fact]
    public void Another_customer_gets_403_for_the_wallet_and_the_account()
    {
        var guard = Guard(FakeCurrentUser.As(PayLinkRoles.Customer));

        Assert.ThrowsAny<ForbiddenException>(() => guard.EnsureCanReadWallet(WalletId));
        Assert.ThrowsAny<ForbiddenException>(() => guard.EnsureCanReadAccount(AccountId));
    }

    [Theory]
    [InlineData("Support")]
    [InlineData("Admin")]
    public void Staff_can_read_any_wallet_and_account(string role)
    {
        var guard = Guard(FakeCurrentUser.As(role));

        guard.EnsureCanReadWallet(WalletId);
        guard.EnsureCanReadAccount(AccountId);
    }

    [Fact]
    public void Staff_can_read_but_cannot_spend_from_someone_elses_wallet()
        => Assert.ThrowsAny<ForbiddenException>(() => Guard(FakeCurrentUser.As(PayLinkRoles.Admin)).EnsureOwnsWallet(WalletId));

    [Fact]
    public void Anonymous_gets_401_everywhere()
    {
        var guard = Guard(FakeCurrentUser.Anonymous());

        Assert.ThrowsAny<UnauthorizedException>(() => guard.EnsureCanReadWallet(WalletId));
        Assert.ThrowsAny<UnauthorizedException>(() => guard.EnsureCanReadAccount(AccountId));
        Assert.ThrowsAny<UnauthorizedException>(() => guard.EnsureOwnsWallet(WalletId));
        Assert.ThrowsAny<UnauthorizedException>(() => guard.EnsureAgent());
    }

    [Fact]
    public void Only_an_agent_passes_EnsureAgent_and_the_id_comes_from_the_token()
    {
        var agentId = Guid.NewGuid();

        Assert.Equal(agentId, Guard(FakeCurrentUser.As(PayLinkRoles.Agent, agentId)).EnsureAgent());
        Assert.ThrowsAny<ForbiddenException>(() => Guard(FakeCurrentUser.As(PayLinkRoles.Customer)).EnsureAgent());
        Assert.ThrowsAny<ForbiddenException>(() => Guard(FakeCurrentUser.As(PayLinkRoles.Admin)).EnsureAgent());
    }
}

/// <summary>End-to-end MediatR pipeline security tests verifying AuthorizationBehavior enforces rules before handlers.</summary>
public class MediatRSecurityPipelineTests
{
    private static (ISender Sender, FakeCurrentUser CurrentUser, FakeAccountRepository Accounts, FakeWalletRepository Wallets, FakeFeeRuleRepository FeeRules)
        BuildPipeline()
    {
        var currentUser = FakeCurrentUser.Anonymous();
        var accounts = new FakeAccountRepository();
        var wallets = new FakeWalletRepository();
        var topUps = new FakeTopUpRepository();
        var feeRules = new FakeFeeRuleRepository();
        var commissions = new FakeCommissionRepository();
        var outbox = new FakeOutbox();
        var db = new FakeDbContext()
            .RegisterSet(accounts.Items)
            .RegisterSet(wallets.Items)
            .RegisterSet(new List<LedgerEntry>())
            .RegisterSet(feeRules.Items)
            .RegisterSet(commissions.Items);

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AccountsWallet:Currency"] = "EGP",
                ["AccountsWallet:PhoneNumberPattern"] = @"^\+?[0-9]{10,13}$",
                ["AccountsWallet:DefaultPageSize"] = "20",
                ["AccountsWallet:MaxPageSize"] = "100",
                ["AccountsWallet:MinTopUpAmount"] = "5",
                ["AccountsWallet:MaxTopUpAmount"] = "10000",
                ["AccountsWallet:MinPasswordLength"] = "8",
                ["AccountsWallet:PasswordHashIterations"] = "100000",
                ["AccountsWallet:SimulatedDeclinedCardToken"] = "tok_declined",
                ["FeesCommissions:CommissionRate"] = "0.40",
                ["FeesCommissions:DefaultPageSize"] = "20",
                ["FeesCommissions:MaxPageSize"] = "100"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddLogging();
        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(typeof(AccountsWalletModule).Assembly);
            cfg.RegisterServicesFromAssembly(typeof(FeesCommissionsModule).Assembly);
        });
        services.AddAccountsWallet();
        services.AddFeesCommissions();

        // Replace persistence / host ports with in-memory fakes
        services.AddSingleton<TimeProvider>(new FixedTimeProvider(new DateTimeOffset(Now)));
        services.AddSingleton<ICurrentUser>(currentUser);
        services.AddSingleton<ITokenIssuer, FakeTokenIssuer>();
        services.AddSingleton<IOutboxWriter>(outbox);
        services.AddSingleton<IApplicationDbContext>(db);
        services.AddSingleton<IAccountRepository>(accounts);
        services.AddSingleton<IWalletRepository>(wallets);
        services.AddSingleton<ITopUpRepository>(topUps);
        services.AddSingleton<IFeeRuleRepository>(feeRules);
        services.AddSingleton<ICommissionRepository>(commissions);
        services.AddSingleton<IPasswordHasher, FakePasswordHasher>();

        var provider = services.BuildServiceProvider();
        return (provider.GetRequiredService<ISender>(), currentUser, accounts, wallets, feeRules);
    }

    private static void SetUser(FakeCurrentUser target, FakeCurrentUser source)
    {
        target.IsAuthenticated = source.IsAuthenticated;
        target.AccountId = source.AccountId;
        target.WalletId = source.WalletId;
        target.Role = source.Role;
    }

    [Fact]
    public async Task RegisterAccount_allows_anonymous_Customer_but_requires_Admin_for_privileged_roles()
    {
        var (sender, user, accounts, _, _) = BuildPipeline();

        var customerId = await sender.Send(
            new RegisterAccountCommand("01011111111", "Sara", "Password123", AccountType.Customer));
        Assert.Single(accounts.Items, a => a.Id == customerId);

        await Assert.ThrowsAsync<UnauthorizedException>(() => sender.Send(
            new RegisterAccountCommand("01022222222", "Ali", "Password123", AccountType.Agent)));

        SetUser(user, FakeCurrentUser.As(PayLinkRoles.Support));
        await Assert.ThrowsAsync<ForbiddenException>(() => sender.Send(
            new RegisterAccountCommand("01022222222", "Ali", "Password123", AccountType.Agent)));

        SetUser(user, FakeCurrentUser.As(PayLinkRoles.Admin));
        var agentId = await sender.Send(
            new RegisterAccountCommand("01022222222", "Ali", "Password123", AccountType.Agent));
        Assert.Single(accounts.Items, a => a.Id == agentId && a.Type == AccountType.Agent);
    }

    [Fact]
    public async Task Staff_commands_reject_anonymous_and_non_staff_through_MediatR_pipeline()
    {
        var (sender, user, accounts, _, _) = BuildPipeline();
        var target = Account.Register("01012345678", "Sara", AccountType.Customer, "hash", Now);
        accounts.Items.Add(target);

        await Assert.ThrowsAsync<UnauthorizedException>(() => sender.Send(new BlockAccountCommand(target.Id, "test")));

        SetUser(user, FakeCurrentUser.As(PayLinkRoles.Customer, target.Id));
        await Assert.ThrowsAsync<ForbiddenException>(() => sender.Send(new BlockAccountCommand(target.Id, "test")));
        await Assert.ThrowsAsync<ForbiddenException>(() => sender.Send(new UpgradeVerificationCommand(target.Id)));
        await Assert.ThrowsAsync<ForbiddenException>(() => sender.Send(new UnblockAccountCommand(target.Id)));

        SetUser(user, FakeCurrentUser.As(PayLinkRoles.Support));
        await sender.Send(new BlockAccountCommand(target.Id, "fraud"));
        Assert.True(target.IsBlocked);

        await sender.Send(new UnblockAccountCommand(target.Id));
        Assert.False(target.IsBlocked);

        await sender.Send(new UpgradeVerificationCommand(target.Id));
        Assert.Equal(VerificationLevel.Verified, target.VerificationLevel);
    }

    [Fact]
    public async Task Wallet_queries_and_topup_enforce_ownership_and_agent_roles_in_pipeline()
    {
        var (sender, user, accounts, wallets, _) = BuildPipeline();
        var customer = Account.Register("01012345678", "Sara", AccountType.Customer, "hash", Now);
        var wallet = Wallet.Create(customer.Id, "EGP", Now);
        var agent = Account.Register("01199999999", "Agent", AccountType.Agent, "hash", Now);
        accounts.Items.Add(customer);
        accounts.Items.Add(agent);
        wallets.Items.Add(wallet);

        // Stranger cannot read account/balance/history or top up by card
        SetUser(user, FakeCurrentUser.As(PayLinkRoles.Customer));
        await Assert.ThrowsAsync<ForbiddenException>(() => sender.Send(new GetAccountQuery(customer.Id)));
        await Assert.ThrowsAsync<ForbiddenException>(() => sender.Send(new GetWalletBalanceQuery(wallet.Id)));
        await Assert.ThrowsAsync<ForbiddenException>(() => sender.Send(new GetTransactionHistoryQuery(wallet.Id, 1, 10)));
        await Assert.ThrowsAsync<ForbiddenException>(() => sender.Send(
            new TopUpWalletCommand(wallet.Id, 50m, TopUpMethod.Card, "tok_ok", "k1")));

        // Owner can read & card top up, but cannot use AgentCash
        SetUser(user, FakeCurrentUser.As(PayLinkRoles.Customer, customer.Id, wallet.Id));
        var balance = await sender.Send(new GetWalletBalanceQuery(wallet.Id));
        Assert.Equal(0m, balance.Available);
        await sender.Send(new TopUpWalletCommand(wallet.Id, 50m, TopUpMethod.Card, "tok_ok", "k2"));
        Assert.Equal(50m, wallet.Available.Amount);
        await Assert.ThrowsAsync<ForbiddenException>(() => sender.Send(
            new TopUpWalletCommand(wallet.Id, 50m, TopUpMethod.AgentCash, null, "k3")));

        // Agent can top up via AgentCash
        SetUser(user, FakeCurrentUser.As(PayLinkRoles.Agent, agent.Id));
        await sender.Send(new TopUpWalletCommand(wallet.Id, 100m, TopUpMethod.AgentCash, null, "k4"));
        Assert.Equal(150m, wallet.Available.Amount);
    }

    [Fact]
    public async Task FeesCommissions_requests_enforce_Admin_Staff_and_Agent_policies_in_pipeline()
    {
        var (sender, user, _, _, feeRules) = BuildPipeline();
        var input = new FeeRuleInputDto(FeeType.Fixed, null, 2.50m, null, null, null, null, null, null, null);
        var billerId = Guid.NewGuid();

        await Assert.ThrowsAsync<UnauthorizedException>(() => sender.Send(new CreateFeeRuleCommand(billerId, null, input, "ELECTRO")));
        await Assert.ThrowsAsync<UnauthorizedException>(() => sender.Send(new GetFeeRulesQuery(null, false)));
        await Assert.ThrowsAsync<UnauthorizedException>(() => sender.Send(new GetCommissionsQuery(null, null, null, 1, 10)));
        await Assert.ThrowsAsync<UnauthorizedException>(() => sender.Send(new CalculateFeeQuery("ELECTRO", null, null, 100m)));

        // Support can read fee rules and commissions, but cannot create/update fee rules
        SetUser(user, FakeCurrentUser.As(PayLinkRoles.Support));
        await Assert.ThrowsAsync<ForbiddenException>(() => sender.Send(new CreateFeeRuleCommand(billerId, null, input, "ELECTRO")));
        var rulesList = await sender.Send(new GetFeeRulesQuery(null, false));
        Assert.Empty(rulesList);

        // Admin creates and updates rule
        SetUser(user, FakeCurrentUser.As(PayLinkRoles.Admin));
        var ruleId = await sender.Send(new CreateFeeRuleCommand(billerId, null, input, "ELECTRO"));
        await sender.Send(new UpdateFeeRuleCommand(ruleId, input, true, "ELECTRO"));
        Assert.Single(feeRules.Items);

        // Customer can calculate fee quote, cannot list fee rules or view commissions
        SetUser(user, FakeCurrentUser.As(PayLinkRoles.Customer));
        var quote = await sender.Send(new CalculateFeeQuery("ELECTRO", null, null, 350m));
        Assert.Equal(352.50m, quote.TotalAmount);
        await Assert.ThrowsAsync<ForbiddenException>(() => sender.Send(new GetFeeRulesQuery(null, false)));
        await Assert.ThrowsAsync<ForbiddenException>(() => sender.Send(new GetCommissionsQuery(null, null, null, 1, 10)));

        // Agent can query own commissions, forbidden from querying another agent
        var agentId = Guid.NewGuid();
        SetUser(user, FakeCurrentUser.As(PayLinkRoles.Agent, agentId));
        var own = await sender.Send(new GetCommissionsQuery(null, null, null, 1, 10));
        Assert.Empty(own.Items);
        await Assert.ThrowsAsync<ForbiddenException>(() => sender.Send(new GetCommissionsQuery(Guid.NewGuid(), null, null, 1, 10)));
    }
}
