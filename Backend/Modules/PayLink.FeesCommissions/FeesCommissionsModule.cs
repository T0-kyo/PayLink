using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayLink.Contracts.Fees;
using PayLink.Contracts.Security;
using PayLink.FeesCommissions.Application.Authorization;
using PayLink.FeesCommissions.Application.Commands.CreateFeeRule;
using PayLink.FeesCommissions.Application.Commands.UpdateFeeRule;
using PayLink.FeesCommissions.Application.Ports;
using PayLink.FeesCommissions.Application.Queries.CalculateFee;
using PayLink.FeesCommissions.Application.Queries.GetCommissions;
using PayLink.FeesCommissions.Application.Queries.GetFeeRules;
using PayLink.FeesCommissions.Application.Services;
using PayLink.FeesCommissions.Application.Settings;
using PayLink.FeesCommissions.Domain.Factories;
using PayLink.FeesCommissions.Infrastructure.Persistence.Repositories;
using PayLink.FeesCommissions.Infrastructure.Seeding;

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

        // MediatR security pipeline
        services.TryAddEnumerable(ServiceDescriptor.Transient(typeof(IPipelineBehavior<,>), typeof(AuthorizationBehavior<,>)));
        services.AddScoped<IRequestAuthorizer<CreateFeeRuleCommand>, CreateFeeRuleAuthorizer>();
        services.AddScoped<IRequestAuthorizer<UpdateFeeRuleCommand>, UpdateFeeRuleAuthorizer>();
        services.AddScoped<IRequestAuthorizer<GetFeeRulesQuery>, GetFeeRulesAuthorizer>();
        services.AddScoped<IRequestAuthorizer<GetCommissionsQuery>, GetCommissionsAuthorizer>();
        services.AddScoped<IRequestAuthorizer<CalculateFeeQuery>, CalculateFeeAuthorizer>();

        // Public contract exposed to other modules (via PayLink.Contracts only)
        services.AddScoped<FeeCalculator>();
        services.AddScoped<IFeeCalculator>(sp => sp.GetRequiredService<FeeCalculator>());

        services.AddHostedService<FeeRuleSeeder>();

        return services;
    }
}
