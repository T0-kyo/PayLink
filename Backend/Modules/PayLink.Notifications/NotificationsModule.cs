using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayLink.Contracts.Accounts;
using PayLink.Notifications.Application;
using PayLink.Notifications.Application.Ports;
using PayLink.Notifications.Application.Templates;
using PayLink.Notifications.Infrastructure.Adapters;
using PayLink.Notifications.Infrastructure.Workers;

namespace PayLink.Notifications;

public static class NotificationsModule
{
    public static IServiceCollection AddNotifications(this IServiceCollection services, IConfiguration configuration)
    {
        // Options pattern (no hardcoded values)
        services.AddOptions<NotificationSettings>()
            .Bind(configuration.GetSection(NotificationSettings.SectionName));

        services.AddOptions<NotificationTemplates>()
            .Bind(configuration.GetSection(NotificationTemplates.SectionName));

        services.AddOptions<FakeProviderSettings>()
            .Bind(configuration.GetSection(FakeProviderSettings.SectionName));

        services.TryAddSingleton(TimeProvider.System);

        // Ports -> fake adapters (swap for real SMS/Email/Push providers later without touching Application)
        services.AddSingleton<IFakeProviderControl, FakeProviderControl>();
        services.AddScoped<ISmsSender, FakeSmsSender>();
        services.AddScoped<IEmailSender, FakeEmailSender>();
        services.AddScoped<IPushSender, FakePushSender>();

        // Temporary stand-in until the Accounts & Wallet module registers the real IAccountContactService.
        services.TryAddScoped<IAccountContactService, StubAccountContactService>();

        // Delivery
        services.AddScoped<NotificationDeliveryProcessor>();
        services.AddHostedService<NotificationDeliveryWorker>();

        // MediatR handlers are discovered by Host via RegisterServicesFromAssembly(typeof(NotificationsModule).Assembly)
        return services;
    }
}
