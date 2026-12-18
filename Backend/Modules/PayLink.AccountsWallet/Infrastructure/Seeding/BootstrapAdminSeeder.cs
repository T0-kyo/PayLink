using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.AccountsWallet.Application.Settings;
using PayLink.AccountsWallet.Domain.Entities;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.Contracts.Data;

namespace PayLink.AccountsWallet.Infrastructure.Seeding;

/// <summary>
/// Creates the FIRST Admin from configuration if it does not exist yet – otherwise no one could ever create
/// staff or agents. Disabled when AccountsWallet:BootstrapAdminPhone is empty. Failure is logged, never fatal
/// (e.g. the migration has not been applied yet) – the app must still start.
/// </summary>
internal sealed class BootstrapAdminSeeder(
    IServiceScopeFactory scopeFactory,
    IOptions<AccountsWalletSettings> options,
    TimeProvider clock,
    ILogger<BootstrapAdminSeeder> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.BootstrapAdminPhone))
            return;

        try
        {
            if (string.IsNullOrWhiteSpace(settings.BootstrapAdminName)
                || (settings.BootstrapAdminPassword?.Length ?? 0) < settings.MinPasswordLength)
            {
                logger.LogWarning("Bootstrap admin skipped: name or password (min {Min} chars) is not configured.", settings.MinPasswordLength);
                return;
            }

            using var scope = scopeFactory.CreateScope();
            var accounts = scope.ServiceProvider.GetRequiredService<IAccountRepository>();
            var wallets = scope.ServiceProvider.GetRequiredService<IWalletRepository>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

            var phone = settings.BootstrapAdminPhone.Trim();
            if (await accounts.ExistsByPhoneAsync(phone, ct))
                return;

            var now = clock.GetUtcNow().UtcDateTime;
            var admin = Account.Register(phone, settings.BootstrapAdminName, AccountType.Admin,
                hasher.Hash(settings.BootstrapAdminPassword!), now);

            accounts.Add(admin);
            wallets.Add(Wallet.Create(admin.Id, settings.Currency, now));
            await db.SaveChangesAsync(ct);

            logger.LogInformation("Bootstrap admin account {AccountId} created.", admin.Id);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Bootstrap admin could not be created (is the database migrated?). Continuing without it.");
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
