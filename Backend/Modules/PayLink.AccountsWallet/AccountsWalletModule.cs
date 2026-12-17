using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.AccountsWallet.Application.Services;
using PayLink.AccountsWallet.Application.Settings;
using PayLink.AccountsWallet.Infrastructure.Adapters;
using PayLink.AccountsWallet.Infrastructure.Seeding;
using PayLink.AccountsWallet.Infrastructure.Persistence.Repositories;
using PayLink.Contracts.Wallet;

namespace PayLink.AccountsWallet;

/// <summary>DI registration ONLY. MediatR handlers are picked up by the Host's assembly scan.</summary>
public static class AccountsWalletModule
{
    public static IServiceCollection AddAccountsWallet(this IServiceCollection services)
    {
        // Options Pattern – fail fast at startup if appsettings.json is incomplete.
        services.AddOptions<AccountsWalletSettings>()
            .BindConfiguration(AccountsWalletSettings.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);

        // Ports → adapters
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<IWalletRepository, WalletRepository>();
        services.AddScoped<ITopUpRepository, TopUpRepository>();
        services.AddScoped<ICardPaymentGateway, SimulatedCardPaymentAdapter>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();

        // Authorization helper (needs ICurrentUser / IOutbox / ITokenIssuer, which the Host provides).
        services.AddScoped<AccessGuard>();
        services.AddHostedService<BootstrapAdminSeeder>();

        // Public contract exposed to other modules (via PayLink.Contracts only)
        services.AddScoped<IWalletService, WalletService>();

        return services;
    }
}
