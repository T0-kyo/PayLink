using Microsoft.Extensions.Options;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.AccountsWallet.Application.Settings;
using PayLink.AccountsWallet.Domain.Entities;
using PayLink.Shared.ValueObjects;

namespace PayLink.UnitTests.AccountsWallet;

internal static class TestData
{
    public static readonly DateTime Now = new(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);

    public static Money M(decimal amount) => new(amount);

    public static IOptions<AccountsWalletSettings> Settings() => Options.Create(new AccountsWalletSettings
    {
        Currency = "EGP",
        PhoneNumberPattern = @"^\+?[0-9]{10,13}$",
        DefaultPageSize = 20,
        MaxPageSize = 100,
        MinTopUpAmount = 5m,
        MaxTopUpAmount = 10_000m,
        SimulatedDeclinedCardToken = "tok_declined"
    });
}

internal sealed class FakeAccountRepository : IAccountRepository
{
    public List<Account> Items { get; } = new();

    public Task<Account?> GetByIdAsync(Guid accountId, CancellationToken ct)
        => Task.FromResult(Items.FirstOrDefault(a => a.Id == accountId));

    public Task<bool> ExistsByPhoneAsync(string phone, CancellationToken ct)
        => Task.FromResult(Items.Any(a => a.Phone == phone));

    public void Add(Account account) => Items.Add(account);
}

internal sealed class FakeWalletRepository : IWalletRepository
{
    public List<Wallet> Items { get; } = new();

    public Task<Wallet?> GetByIdWithEntriesAsync(Guid walletId, CancellationToken ct)
        => Task.FromResult(Items.FirstOrDefault(w => w.Id == walletId));

    public void Add(Wallet wallet) => Items.Add(wallet);
}

internal sealed class FakeTopUpRepository : ITopUpRepository
{
    public List<TopUp> Items { get; } = new();
    public void Add(TopUp topUp) => Items.Add(topUp);
}

internal sealed class FakeCardGateway(string declinedToken = "tok_declined") : ICardPaymentGateway
{
    public int Calls { get; private set; }

    public Task<CardChargeResult> ChargeAsync(string cardToken, Money amount, string reference, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult(cardToken == declinedToken
            ? new CardChargeResult(false, "Card was declined by the issuer.")
            : new CardChargeResult(true, null));
    }
}
