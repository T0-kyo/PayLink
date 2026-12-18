namespace PayLink.Notifications.Application;

/// <summary>
/// Bound from the "Email" section of appsettings.json (Options pattern).
/// The provider decides which adapter is registered for the email channel:
/// Auto = real SMTP when it is configured, otherwise the fake provider.
/// </summary>
public class EmailSettings
{
    public const string SectionName = "Email";

    public string Provider { get; set; } = EmailProviders.Auto;
}

public static class EmailProviders
{
    /// <summary>Real SMTP when the settings are complete, otherwise the fake provider.</summary>
    public const string Auto = "Auto";

    /// <summary>Real SMTP. Falls back to the fake provider when the settings are incomplete.</summary>
    public const string Smtp = "Smtp";

    /// <summary>Always the fake provider (demos, tests, no credentials).</summary>
    public const string Fake = "Fake";
}
