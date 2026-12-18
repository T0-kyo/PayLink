namespace PayLink.Notifications.Infrastructure.Adapters;

/// <summary>Initial state of the fake providers, bound from "FakeNotificationProviders" in appsettings.json.</summary>
public class FakeProviderSettings
{
    public const string SectionName = "FakeNotificationProviders";

    public bool SmsShouldFail { get; set; }
    public bool EmailShouldFail { get; set; }
    public bool PushShouldFail { get; set; }
}
