namespace PayLink.Host.Configuration;

public class IdempotencySettings
{
    public const string SectionName = "Idempotency";
    public int StaleProcessingMinutes { get; set; }
}