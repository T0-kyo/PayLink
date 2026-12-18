using PayLink.AccountsWallet.Application.Commands.Login;
using PayLink.AccountsWallet.Application.Services;
using PayLink.AccountsWallet.Domain.Entities;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.AccountsWallet.Infrastructure.Adapters;
using PayLink.Contracts.Security;
using PayLink.Shared.Exceptions;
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
