using System.ComponentModel.DataAnnotations;

namespace PayLink.FeesCommissions.Application.Settings;

/// <summary>
/// Options Pattern (guardrail #2). Section "FeesCommissions" in appsettings.json – no defaults in code.
/// Fee amounts themselves are NOT here: they are admin-editable <c>FeeRule</c> rows (FR-24).
/// </summary>
public sealed class FeesCommissionsSettings
{
    public const string SectionName = "FeesCommissions";

    /// <summary>Agent commission as a fraction of the service fee: 0.40 = 40 %.</summary>
    [Range(0.0001, 1.0)]
    public decimal CommissionRate { get; init; }

    [Range(1, 1000)]
    public int DefaultPageSize { get; init; }

    [Range(1, 1000)]
    public int MaxPageSize { get; init; }
}
