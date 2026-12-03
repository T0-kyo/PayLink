using PayLink.Api.Modules.PaymentProcessing.Adapters;
using PayLink.Api.Modules.PaymentProcessing.Application;
using PayLink.Api.Modules.PaymentProcessing.Domain.Fraud;
using PayLink.Api.Modules.PaymentProcessing.Ports;

namespace PayLink.Api.Modules.PaymentProcessing;

public static class PaymentProcessingModule
{
    public static IServiceCollection AddPaymentProcessing(this IServiceCollection services)
    {
        // Fraud Chain of Responsibility
        services.AddSingleton<IFraudCheckHandler>(_ =>
        {
            var blocked = new AccountBlockedHandler();
            var velocity = new VelocityHandler(maxPaymentsPerMinute: 5);
            var dailyLimit = new DailyLimitHandler(basicLimit: 5000m, verifiedLimit: 30000m);

            blocked.SetNext(velocity).SetNext(dailyLimit);
            return blocked;
        });

        // Ports -> Temporary Adapters
        services.AddSingleton<IPaymentRepository, InMemoryPaymentRepository>();
        services.AddScoped<IWalletPort, StubWalletPort>();
        services.AddScoped<IFeeCalculatorPort, StubFeeCalculatorPort>();
        services.AddScoped<IBillerGateway, StubBillerGateway>();
        services.AddScoped<IEventPublisher, StubEventPublisher>();

        // Orchestrator
        services.AddScoped<PaymentOrchestrator>();

        return services;
    }
}