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

        services.AddOptions<EmailSettings>()
            .Bind(configuration.GetSection(EmailSettings.SectionName));

        services.AddOptions<SmtpSettings>()
            .Bind(configuration.GetSection(SmtpSettings.SectionName));

        services.TryAddSingleton(TimeProvider.System);

        // Ports -> fake adapters (swap for real SMS/Email/Push providers later without touching Application)
        services.AddSingleton<IFakeProviderControl, FakeProviderControl>();
        services.AddScoped<ISmsSender, FakeSmsSender>();
        services.AddScoped<IPushSender, FakePushSender>();

        // Email: real SMTP when it is configured, the fake provider otherwise.
        if (UsesSmtp(configuration))
            services.AddScoped<IEmailSender, SmtpEmailSender>();
        else
            services.AddScoped<IEmailSender, FakeEmailSender>();

        services.AddHostedService<EmailProviderStartupCheck>();

        // Temporary stand-in until the Accounts & Wallet module registers the real IAccountContactService.
        services.TryAddScoped<IAccountContactService, StubAccountContactService>();

        // Delivery
        services.AddScoped<NotificationDeliveryProcessor>();
        services.AddHostedService<NotificationDeliveryWorker>();

        // MediatR handlers are discovered by Host via RegisterServicesFromAssembly(typeof(NotificationsModule).Assembly)
        return services;
    }

    /// <summary>
    /// Email:Provider decides: "Fake" always uses the fake adapter, "Smtp" uses real SMTP when the
    /// settings are complete, and "Auto" (the default) does the same without having to set the flag.
    /// Missing or incomplete settings never break startup - the fake provider takes over.
    /// </summary>
    private static bool UsesSmtp(IConfiguration configuration)
    {
        var email = configuration.GetSection(EmailSettings.SectionName).Get<EmailSettings>() ?? new EmailSettings();
        var smtp = configuration.GetSection(SmtpSettings.SectionName).Get<SmtpSettings>() ?? new SmtpSettings();

        return email.Provider.Trim().ToUpperInvariant() switch
        {
            "FAKE" => false,
            "SMTP" => smtp.IsConfigured,
            _ => smtp.IsConfigured
        };
    }
}
