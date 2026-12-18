using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.AccountsWallet.Application.Settings;
using PayLink.AccountsWallet.Domain.Entities;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.Contracts.Data;
using PayLink.Shared.ValueObjects;

namespace PayLink.AccountsWallet.Infrastructure.Seeding;

/// <summary>
/// Idempotently seeds funded demo accounts configured via <see cref="DemoSeedSettings"/>.
/// Credentials are NEVER hardcoded in source or committed to Git; seeding is disabled unless
/// DemoSeed:Enabled=true and passwords are provided through environment / user-secrets.
/// </summary>
internal sealed class DemoAccountsSeeder(
    IServiceScopeFactory scopeFactory,
    IOptions<DemoSeedSettings> demoOptions,
    IOptions<AccountsWalletSettings> walletOptions,
    TimeProvider clock,
    ILogger<DemoAccountsSeeder> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        var demo = demoOptions.Value;
        if (!demo.Enabled || demo.Accounts.Count == 0)
            return;

        try
        {
            var settings = walletOptions.Value;

            using var scope = scopeFactory.CreateScope();
            var accounts = scope.ServiceProvider.GetRequiredService<IAccountRepository>();
            var wallets = scope.ServiceProvider.GetRequiredService<IWalletRepository>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

            var now = clock.GetUtcNow().UtcDateTime;
            var added = 0;

            foreach (var entry in demo.Accounts)
            {
                if (string.IsNullOrWhiteSpace(entry.Phone)
                    || string.IsNullOrWhiteSpace(entry.Name)
                    || string.IsNullOrEmpty(entry.Password)
                    || entry.Password.Length < settings.MinPasswordLength)
                {
                    logger.LogWarning(
                        "Skipping demo account seed for phone '{Phone}': name or password (min {Min} chars) missing.",
                        entry.Phone,
                        settings.MinPasswordLength);
                    continue;
                }

                if (!Enum.TryParse<AccountType>(entry.Role, ignoreCase: true, out var accountType))
                {
                    logger.LogWarning("Skipping demo account seed for phone '{Phone}': invalid role '{Role}'.", entry.Phone, entry.Role);
                    continue;
                }

                var phone = entry.Phone.Trim();
                if (await accounts.ExistsByPhoneAsync(phone, ct))
                    continue;

                var account = Account.Register(phone, entry.Name.Trim(), accountType, hasher.Hash(entry.Password), now);
                if (entry.Verified)
                    account.UpgradeToVerified(now);

                var wallet = Wallet.Create(account.Id, settings.Currency, now);
                if (entry.InitialBalance > 0m)
                    wallet.Credit(new Money(entry.InitialBalance), $"seed:demo:{account.Id:N}", now);

                accounts.Add(account);
                wallets.Add(wallet);
                added++;
            }

            if (added > 0)
            {
                await db.SaveChangesAsync(ct);
                logger.LogInformation("Seeded {Count} funded demo account(s).", added);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Demo accounts could not be seeded (is the database migrated?). Continuing without them.");
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
