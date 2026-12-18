using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayLink.Audit.Application;
using PayLink.Contracts.Audit;

namespace PayLink.Audit;

public static class AuditModule
{
    public static IServiceCollection AddAudit(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);

        // The single IAuditLogger the other modules inject through PayLink.Contracts.
        services.TryAddScoped<IAuditLogger, AuditLogService>();

        // MediatR handlers are discovered by Host via RegisterServicesFromAssembly(typeof(AuditModule).Assembly)
        return services;
    }
}
