namespace PayLink.PaymentProcessing.Configurations;

public class FraudSettings
{
    public const string SectionName = "FraudSettings";

    public int MaxPaymentsPerMinute { get; set; } = 5;
    public decimal BasicDailyLimit { get; set; } = 5000m;
    public decimal VerifiedDailyLimit { get; set; } = 30000m;

    /// <summary>Business day for the daily limits (decision #1: 00:00-23:59 Cairo time).</summary>
    public string TimeZoneId { get; set; } = "Africa/Cairo";
}