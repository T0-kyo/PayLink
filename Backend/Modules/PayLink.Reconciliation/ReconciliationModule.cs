using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayLink.Reconciliation.Application;
using PayLink.Reconciliation.Configurations;
using PayLink.Reconciliation.Infrastructure.Workers;

namespace PayLink.Reconciliation;

public static class ReconciliationModule
{
    public static IServiceCollection AddReconciliation(this IServiceCollection services, IConfiguration configuration)
    {
        // Options pattern (no hardcoded values)
        services.AddOptions<ReconciliationSettings>()
            .Bind(configuration.GetSection(ReconciliationSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);

        // The comparison itself, plus the nightly run.
        services.AddScoped<ReconciliationService>();
        services.AddHostedService<NightlyReconciliationWorker>();

        // MediatR handlers are discovered by Host via RegisterServicesFromAssembly(typeof(ReconciliationModule).Assembly)
        return services;
    }
}
