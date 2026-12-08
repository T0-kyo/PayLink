namespace PayLink.Host.Configuration;

public class OutboxSettings
{
    public const string SectionName = "Outbox";
    public int PollingIntervalSeconds { get; set; }
    public int BatchSize { get; set; }
}