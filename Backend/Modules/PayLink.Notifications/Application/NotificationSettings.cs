namespace PayLink.Notifications.Application;

/// <summary>Bound from the "Notifications" section of appsettings.json (Options pattern).</summary>
public class NotificationSettings
{
    public const string SectionName = "Notifications";

    public int PollingIntervalSeconds { get; set; } = 5;
    public int BatchSize { get; set; } = 20;

    /// <summary>Retries AFTER the first failed attempt (brief 2.6 / FR-23: 3).</summary>
    public int MaxRetries { get; set; } = 3;

    public int RetryDelaySeconds { get; set; } = 30;
    public int SendTimeoutSeconds { get; set; } = 10;
    public int MaxQueryResults { get; set; } = 100;
}
