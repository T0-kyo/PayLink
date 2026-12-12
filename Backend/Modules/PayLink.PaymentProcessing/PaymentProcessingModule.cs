using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Fees;
using PayLink.Contracts.Wallet;
using PayLink.PaymentProcessing.Application;
using PayLink.PaymentProcessing.Configurations;
using PayLink.PaymentProcessing.Domain.Fraud;
using PayLink.PaymentProcessing.Infrastructure.Adapters;
using PayLink.PaymentProcessing.Infrastructure.Persistence;
using PayLink.PaymentProcessing.Infrastructure.BackgroundServices;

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

        // 3. Fraud Chain of Responsibility using IOptions<FraudSettings>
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

        // 4. Persistence & Stubs
        services.AddScoped<IPaymentRepository, EfPaymentRepository>();
        services.AddScoped<IWalletService, StubWallet>();
        services.AddScoped<IFeeCalculator, StubFeeCalculator>();
        services.AddScoped<IBillerGateway, StubBillerGateway>();

        // 5. Orchestrator
        services.AddScoped<PaymentOrchestrator>();
        services.AddHostedService<UnknownPaymentRetryService>();
        return services;
    }
}