using System.ComponentModel.DataAnnotations;


namespace PayLink.BillerIntegration.Configuration;

public class BillerSettings
{
    public const string SectionName = "Billers";

    [Required]
    public string ElectroCoBaseUrl { get; set; } = string.Empty;

    [Required]
    public string AquaCoBaseUrl { get; set; } = string.Empty;

    [Required]
    public string TopUpNetBaseUrl { get; set; } = string.Empty;

    [Required]
    public string NetCoBaseUrl { get; set; } = string.Empty;

    [Range(1, int.MaxValue)]
    public int TimeoutSeconds { get; set; }

    [Required]
    public string CallbackUrl { get; set; } = string.Empty;

    [Required]
    public string ElectroCoSigningSecret { get; set; } = "electroco-v2-dev-secret";
}