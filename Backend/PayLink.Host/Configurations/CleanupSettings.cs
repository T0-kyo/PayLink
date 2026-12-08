namespace PayLink.Host.Configuration;

public class CleanupSettings
{
    public const string SectionName = "Cleanup";

    public int IntervalHours { get; set; }
    public int IdempotencyRetentionHours { get; set; }
    public int OutboxRetentionDays { get; set; }
}