using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayLink.Contracts.Fees;
using PayLink.FeesCommissions.Application.Ports;
using PayLink.FeesCommissions.Application.Services;
using PayLink.FeesCommissions.Application.Settings;
using PayLink.FeesCommissions.Domain.Factories;
using PayLink.FeesCommissions.Infrastructure.Persistence.Repositories;

namespace PayLink.FeesCommissions;

/// <summary>DI registration ONLY. MediatR handlers (incl. the PaymentCompleted event handler) are found by the Host's assembly scan.</summary>
public static class FeesCommissionsModule
{
    public static IServiceCollection AddFeesCommissions(this IServiceCollection services)
    {
        services.AddOptions<FeesCommissionsSettings>()
            .BindConfiguration(FeesCommissionsSettings.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);

        services.AddSingleton<FeeStrategyFactory>(); // stateless
        services.AddScoped<IFeeRuleRepository, FeeRuleRepository>();
        services.AddScoped<ICommissionRepository, CommissionRepository>();
        services.AddScoped<CommissionCalculator>();
        services.AddScoped<CommissionAccessPolicy>(); // needs ICurrentUser (Host)

        // Public contract exposed to other modules (via PayLink.Contracts only)
        services.AddScoped<IFeeCalculator, FeeCalculator>();

        return services;
    }
}
