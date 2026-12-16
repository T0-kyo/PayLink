using System.ComponentModel.DataAnnotations;


namespace PayLink.PaymentProcessing.Configurations;

public class UnknownRetrySettings
{
    public const string SectionName = "UnknownRetry";

    [Range(1, 3600)]
    public int PollingIntervalSeconds { get; set; } = 30;

    [Range(1, 1000)]
    public int BatchSize { get; set; } = 50;
}