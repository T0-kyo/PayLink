using System.ComponentModel.DataAnnotations;

namespace PayLink.Reconciliation.Configurations;

/// <summary>Bound from the "Reconciliation" section of appsettings.json (Options pattern).</summary>
public class ReconciliationSettings
{
    public const string SectionName = "Reconciliation";

    public bool Enabled { get; set; } = true;

    /// <summary>Billers whose settlement files are compared nightly.</summary>
    public string[] Billers { get; set; } = ["ELECTRO", "NETCO"];

    /// <summary>Timezone the business day is measured in.</summary>
    public string TimeZoneId { get; set; } = "Africa/Cairo";

    /// <summary>Local hour after which the previous business day is reconciled.</summary>
    [Range(0, 23)]
    public int RunHourLocal { get; set; } = 1;

    [Range(1, 86400)]
    public int PollingIntervalSeconds { get; set; } = 300;

    [Range(1, 10000)]
    public int BatchSize { get; set; } = 500;

    [Range(1, 1000)]
    public int MaxQueryResults { get; set; } = 200;
}
