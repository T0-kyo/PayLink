using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Payments;
using PayLink.Contracts.Reconciliation;
using PayLink.PaymentProcessing.Application;
using PayLink.PaymentProcessing.Configurations;
using PayLink.PaymentProcessing.Domain.Fraud;
using PayLink.PaymentProcessing.Infrastructure.BackgroundServices;
using PayLink.PaymentProcessing.Infrastructure.Persistence;


namespace PayLink.PaymentProcessing;

public static class PaymentProcessingModule
{
    public static IServiceCollection AddPaymentProcessing(this IServiceCollection services)
    {
        // MediatR handlers are registered by the Host's assembly scan.

        // 1. Bind FraudSettings from appsettings.json ("FraudSettings" section)
        services.AddOptions<FraudSettings>()
            .BindConfiguration(FraudSettings.SectionName);

        // 2. Bind UnknownRetrySettings ("UnknownRetry" section) — fail fast if missing/invalid
        services.AddOptions<UnknownRetrySettings>()
            .BindConfiguration(UnknownRetrySettings.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // 3. Runtime fraud-limits store (FR-24) & Fraud Chain of Responsibility
        services.AddSingleton<FraudSettingsStore>();
        services.AddScoped<IFraudCheckHandler>(sp =>
        {
            var settings = sp.GetRequiredService<FraudSettingsStore>().Current;

            var blocked = new AccountBlockedHandler();
            var velocity = new VelocityHandler(maxPaymentsPerMinute: settings.MaxPaymentsPerMinute);
            var dailyLimit = new DailyLimitHandler(
                basicLimit: settings.BasicDailyLimit,
                verifiedLimit: settings.VerifiedDailyLimit);

            blocked.SetNext(velocity).SetNext(dailyLimit);
            return blocked;
        });

        // 4. Persistence (real IWalletService & IFeeCalculator come from AccountsWallet & FeesCommissions)
        services.AddScoped<IPaymentRepository, EfPaymentRepository>();
        services.AddScoped<IPaymentReconciliationReader, EfPaymentReconciliationReader>();

        // 5. Orchestrator & Callback service
        services.AddScoped<PaymentOrchestrator>();
        services.AddScoped<IPaymentCallbackService, PaymentCallbackService>();

        // 6. Background worker for Unknown payment retries (1m / 5m / 15m)
        services.AddHostedService<UnknownPaymentRetryService>();

        return services;
    }
}
