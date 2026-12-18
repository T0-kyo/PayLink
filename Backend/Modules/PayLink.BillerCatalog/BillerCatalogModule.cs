using Microsoft.Extensions.DependencyInjection;
using PayLink.BillerCatalog.Application;
using PayLink.Contracts.Billers;


namespace PayLink.BillerCatalog;

public static class BillerCatalogModule
{
    public static IServiceCollection AddBillerCatalog(this IServiceCollection services)
    {
        services.AddScoped<IBillerCatalogService, BillerCatalogService>();

        return services;
    }
}