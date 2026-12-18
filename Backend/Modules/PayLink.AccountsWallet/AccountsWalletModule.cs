using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayLink.AccountsWallet.Application.Authorization;
using PayLink.AccountsWallet.Application.Commands.BlockAccount;
using PayLink.AccountsWallet.Application.Commands.RegisterAccount;
using PayLink.AccountsWallet.Application.Commands.TopUpWallet;
using PayLink.AccountsWallet.Application.Commands.UnblockAccount;
using PayLink.AccountsWallet.Application.Commands.UpgradeVerification;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.AccountsWallet.Application.Queries.GetAccount;
using PayLink.AccountsWallet.Application.Queries.GetTransactionHistory;
using PayLink.AccountsWallet.Application.Queries.GetWalletBalance;
using PayLink.AccountsWallet.Application.Services;
using PayLink.AccountsWallet.Application.Settings;
using PayLink.AccountsWallet.Infrastructure.Adapters;
using PayLink.AccountsWallet.Infrastructure.Persistence.Repositories;
using PayLink.AccountsWallet.Infrastructure.Seeding;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Security;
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

        services.AddOptions<DemoSeedSettings>()
            .BindConfiguration(DemoSeedSettings.SectionName);

        services.TryAddSingleton(TimeProvider.System);

        // Ports → adapters
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<IWalletRepository, WalletRepository>();
        services.AddScoped<ITopUpRepository, TopUpRepository>();
        services.AddScoped<ICardPaymentGateway, SimulatedCardPaymentAdapter>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();

        // Authorization helper & MediatR security pipeline
        services.AddScoped<AccessGuard>();
        services.TryAddEnumerable(ServiceDescriptor.Transient(typeof(IPipelineBehavior<,>), typeof(AuthorizationBehavior<,>)));
        services.AddScoped<IRequestAuthorizer<RegisterAccountCommand>, RegisterAccountAuthorizer>();
        services.AddScoped<IRequestAuthorizer<BlockAccountCommand>, BlockAccountAuthorizer>();
        services.AddScoped<IRequestAuthorizer<UnblockAccountCommand>, UnblockAccountAuthorizer>();
        services.AddScoped<IRequestAuthorizer<UpgradeVerificationCommand>, UpgradeVerificationAuthorizer>();
        services.AddScoped<IRequestAuthorizer<GetAccountQuery>, GetAccountAuthorizer>();
        services.AddScoped<IRequestAuthorizer<GetWalletBalanceQuery>, GetWalletBalanceAuthorizer>();
        services.AddScoped<IRequestAuthorizer<GetTransactionHistoryQuery>, GetTransactionHistoryAuthorizer>();
        services.AddScoped<IRequestAuthorizer<TopUpWalletCommand>, TopUpWalletAuthorizer>();

        services.AddHostedService<BootstrapAdminSeeder>();
        services.AddHostedService<DemoAccountsSeeder>();

        // Public contracts exposed to other modules (via PayLink.Contracts only)
        services.AddScoped<WalletService>();
        services.AddScoped<IWalletService>(sp => sp.GetRequiredService<WalletService>());
        services.AddScoped<IWalletCreditService>(sp => sp.GetRequiredService<WalletService>());
        services.AddScoped<IAccountLookupService, AccountLookupService>();
        services.AddScoped<IAccountContactService, AccountContactService>();

        return services;
    }
}
