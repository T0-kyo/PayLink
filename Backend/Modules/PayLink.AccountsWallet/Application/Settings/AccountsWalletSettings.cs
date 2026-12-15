using System.ComponentModel.DataAnnotations;

namespace PayLink.AccountsWallet.Application.Settings;

/// <summary>
/// Options Pattern (guardrail #2): every tunable value lives in appsettings.json under
/// "AccountsWallet" – there are deliberately NO defaults here, so a missing value fails at startup.
/// </summary>
public sealed class AccountsWalletSettings
{
    public const string SectionName = "AccountsWallet";

    /// <summary>ISO currency code of newly created wallets (EGP).</summary>
    [Required, StringLength(3, MinimumLength = 3)]
    public string Currency { get; init; } = string.Empty;

    /// <summary>Regex a phone number must match when registering.</summary>
    [Required]
    public string PhoneNumberPattern { get; init; } = string.Empty;

    [Range(1, 1000)]
    public int DefaultPageSize { get; init; }

    [Range(1, 1000)]
    public int MaxPageSize { get; init; }

    [Range(0.01, 1_000_000)]
    public decimal MinTopUpAmount { get; init; }

    [Range(0.01, 1_000_000)]
    public decimal MaxTopUpAmount { get; init; }

    /// <summary>Simulated card gateway: this token is always declined (used by tests / demos).</summary>
    [Required]
    public string SimulatedDeclinedCardToken { get; init; } = string.Empty;
}
