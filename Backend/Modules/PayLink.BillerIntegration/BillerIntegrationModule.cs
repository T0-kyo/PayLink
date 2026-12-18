using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PayLink.BillerIntegration.Application;
using PayLink.BillerIntegration.Configuration;
using PayLink.BillerIntegration.Infrastructure;
using PayLink.BillerIntegration.Infrastructure.Adapters;
using PayLink.BillerIntegration.Infrastructure.Settlement;
using PayLink.Contracts.Billers;


namespace PayLink.BillerIntegration;

public static class BillerIntegrationModule
{
    public static IServiceCollection AddBillerIntegration(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<BillerSettings>()
            .Bind(configuration.GetSection(BillerSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddHttpClient(BillerClientNames.ElectroCo, (sp, client) =>
        {
            var settings = sp.GetRequiredService<IOptions<BillerSettings>>().Value;
            client.BaseAddress = new Uri(settings.ElectroCoBaseUrl);
            client.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);
        });

        services.AddHttpClient(BillerClientNames.AquaCo, (sp, client) =>
        {
            var settings = sp.GetRequiredService<IOptions<BillerSettings>>().Value;
            client.BaseAddress = new Uri(settings.AquaCoBaseUrl);
            client.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);
        });

        services.AddHttpClient(BillerClientNames.TopUpNet, (sp, client) =>
        {
            var settings = sp.GetRequiredService<IOptions<BillerSettings>>().Value;
            client.BaseAddress = new Uri(settings.TopUpNetBaseUrl);
            client.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);
        });

        services.AddHttpClient(BillerClientNames.NetCo, (sp, client) =>
        {
            var settings = sp.GetRequiredService<IOptions<BillerSettings>>().Value;
            client.BaseAddress = new Uri(settings.NetCoBaseUrl);
            client.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);
        });

        services.AddScoped<ElectroCoAdapter>();
        services.AddScoped<IBillerAdapter>(sp => sp.GetRequiredService<ElectroCoAdapter>());
        services.AddScoped<IInquiryAdapter>(sp => sp.GetRequiredService<ElectroCoAdapter>());
        services.AddScoped<ISettlementAdapter>(sp => sp.GetRequiredService<ElectroCoAdapter>());

        services.AddScoped<AquaCoAdapter>();
        services.AddScoped<IBillerAdapter>(sp => sp.GetRequiredService<AquaCoAdapter>());
        services.AddScoped<IInquiryAdapter>(sp => sp.GetRequiredService<AquaCoAdapter>());

        services.AddScoped<TopUpNetAdapter>();
        services.AddScoped<IBillerAdapter>(sp => sp.GetRequiredService<TopUpNetAdapter>());

        services.AddScoped<NetCoAdapter>();
        services.AddScoped<IBillerAdapter>(sp => sp.GetRequiredService<NetCoAdapter>());
        services.AddScoped<ISettlementAdapter>(sp => sp.GetRequiredService<NetCoAdapter>());

        services.AddScoped<BillerAdapterFactory>();

        services.AddScoped<ISettlementFileParser, SettlementFileParser>();

        services.AddScoped<BillerGateway>();
        services.AddScoped<IBillerGateway>(sp => sp.GetRequiredService<BillerGateway>());
        services.AddScoped<ISettlementGateway>(sp => sp.GetRequiredService<BillerGateway>());

        return services;
    }
}