using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Fees;
using PayLink.Contracts.Payments;
using PayLink.Contracts.Reconciliation;
using PayLink.Contracts.Wallet;
using PayLink.PaymentProcessing.Application;
using PayLink.PaymentProcessing.Configurations;
using PayLink.PaymentProcessing.Domain.Fraud;
using PayLink.PaymentProcessing.Infrastructure.Adapters;
using PayLink.PaymentProcessing.Infrastructure.BackgroundServices;
using PayLink.PaymentProcessing.Infrastructure.Persistence;


namespace PayLink.PaymentProcessing;

public static class PaymentProcessingModule
{
    public static IServiceCollection AddPaymentProcessing(this IServiceCollection services)
    {
        // 1. Register MediatR Handlers in this assembly
        services.AddMediatR(cfg =>
            cfg.RegisterServicesFromAssembly(typeof(PaymentProcessingModule).Assembly));

        // 2. Bind FraudSettings from appsettings.json ("FraudSettings" section)
        services.AddOptions<FraudSettings>()
            .BindConfiguration(FraudSettings.SectionName);

        // 3. Bind UnknownRetrySettings ("UnknownRetry" section) — fail fast if missing/invalid
        services.AddOptions<UnknownRetrySettings>()
            .BindConfiguration(UnknownRetrySettings.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // 4. Fraud Chain of Responsibility using IOptions<FraudSettings>
        services.AddScoped<IFraudCheckHandler>(sp =>
        {
            var settings = sp.GetRequiredService<IOptions<FraudSettings>>().Value;

            var blocked = new AccountBlockedHandler();
            var velocity = new VelocityHandler(maxPaymentsPerMinute: settings.MaxPaymentsPerMinute);
            var dailyLimit = new DailyLimitHandler(
                basicLimit: settings.BasicDailyLimit,
                verifiedLimit: settings.VerifiedDailyLimit);

            blocked.SetNext(velocity).SetNext(dailyLimit);
            return blocked;
        });

        // 5. Persistence & Stubs
        services.AddScoped<IPaymentRepository, EfPaymentRepository>();
        services.AddScoped<IPaymentReconciliationReader, EfPaymentReconciliationReader>();
        services.AddScoped<IWalletService, StubWallet>();
        services.AddScoped<IFeeCalculator, StubFeeCalculator>();

        // 6. Orchestrator & Callback service
        services.AddScoped<PaymentOrchestrator>();
        services.AddScoped<IPaymentCallbackService, PaymentCallbackService>();

        // 7. Background worker for Unknown payment retries (1m / 5m / 15m)
        services.AddHostedService<UnknownPaymentRetryService>();

        return services;
    }
}