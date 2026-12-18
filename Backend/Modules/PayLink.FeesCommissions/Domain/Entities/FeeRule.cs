using PayLink.FeesCommissions.Domain.Enums;
using PayLink.FeesCommissions.Domain.ValueObjects;
using PayLink.Shared.Entities;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;

namespace PayLink.FeesCommissions.Domain.Entities;

/// <summary>
/// Admin-editable fee configuration for one biller (optionally one service of it) – FR-16, FR-24.
/// Stored in the database so fees change WITHOUT a redeploy. The numbers (2.50, 1.5%, 200 …) are
/// data in this table, never constants in code.
/// </summary>
public sealed class FeeRule : BaseEntity
{
    private FeeRule()
    {
        // Required by EF Core.
    }

    public Guid BillerId { get; private set; }
    /// <summary>Optional external code (e.g., ELECTRO, AQUA, TOPUP) used by Payment Processing via IFeeCalculator.</summary>
    public string? BillerCode { get; private set; }
    /// <summary>Null = the rule applies to every service of the biller (service-specific rules win).</summary>
    public Guid? ServiceId { get; private set; }
    public FeeType FeeType { get; private set; }
    /// <summary>Only for <see cref="FeeType.Promotional"/>: the fee charged outside the promotion window.</summary>
    public FeeType? BaseFeeType { get; private set; }

    public Money? FixedAmount { get; private set; }
    /// <summary>In percent: 1.5 means 1.5 %.</summary>
    public decimal? Percentage { get; private set; }
    public Money? MinimumFee { get; private set; }
    public Money? TierThreshold { get; private set; }
    public Money? TierBelowFee { get; private set; }
    public Money? TierAboveFee { get; private set; }
    public DateTime? PromotionStart { get; private set; }
    public DateTime? PromotionEnd { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>The fee type whose formula is evaluated (the base type for promotional rules).</summary>
    public FeeType EffectiveBaseType => FeeType == FeeType.Promotional ? BaseFeeType!.Value : FeeType;

    public static FeeRule Create(
        Guid billerId, Guid? serviceId, FeeRuleParameters parameters, DateTime utcNow, string? billerCode = null)
    {
        var rule = new FeeRule
        {
            BillerId = billerId,
            BillerCode = NormalizeCode(billerCode),
            ServiceId = serviceId,
            IsActive = true,
            CreatedAt = utcNow
        };

        rule.Apply(parameters);
        return rule;
    }

    /// <summary>FR-24: edit an existing rule (all validation re-runs).</summary>
    public void Update(FeeRuleParameters parameters, DateTime utcNow, string? billerCode = null)
    {
        Apply(parameters);
        if (billerCode is not null)
            BillerCode = NormalizeCode(billerCode);
        UpdatedAt = utcNow;
    }

    public void Activate(DateTime utcNow)
    {
        IsActive = true;
        UpdatedAt = utcNow;
    }

    public void Deactivate(DateTime utcNow)
    {
        IsActive = false;
        UpdatedAt = utcNow;
    }

    private void Apply(FeeRuleParameters p)
    {
        if (p.FeeType == FeeType.Promotional)
        {
            if (p.BaseFeeType is null || p.BaseFeeType == FeeType.Promotional)
                throw new DomainException("A promotional rule needs a non-promotional BaseFeeType.");
            if (p.PromotionStart is null || p.PromotionEnd is null)
                throw new DomainException("A promotional rule needs PromotionStart and PromotionEnd.");
            if (p.PromotionEnd <= p.PromotionStart)
                throw new DomainException("PromotionEnd must be after PromotionStart.");
        }
        else if (p.BaseFeeType is not null)
        {
            throw new DomainException("BaseFeeType is only valid for promotional rules.");
        }

        var formula = p.FeeType == FeeType.Promotional ? p.BaseFeeType!.Value : p.FeeType;

        switch (formula)
        {
            case FeeType.Fixed:
                Require(p.FixedAmount, nameof(p.FixedAmount));
                break;

            case FeeType.Percentage:
                Require(p.Percentage, nameof(p.Percentage));
                if (p.Percentage <= 0m || p.Percentage > 100m)
                    throw new DomainException("Percentage must be greater than 0 and at most 100.");
                break;

            case FeeType.Tiered:
                Require(p.TierThreshold, nameof(p.TierThreshold));
                Require(p.TierBelowFee, nameof(p.TierBelowFee));
                Require(p.TierAboveFee, nameof(p.TierAboveFee));
                break;

            default:
                throw new DomainException($"Unsupported fee type '{formula}'.");
        }

        FeeType = p.FeeType;
        BaseFeeType = p.BaseFeeType;
        FixedAmount = p.FixedAmount;
        Percentage = p.Percentage;
        MinimumFee = p.MinimumFee;
        TierThreshold = p.TierThreshold;
        TierBelowFee = p.TierBelowFee;
        TierAboveFee = p.TierAboveFee;
        PromotionStart = p.PromotionStart;
        PromotionEnd = p.PromotionEnd;
    }

    private static void Require(object? value, string field)
    {
        if (value is null)
            throw new DomainException($"{field} is required for this fee type.");
    }

    private static string? NormalizeCode(string? billerCode)
        => string.IsNullOrWhiteSpace(billerCode) ? null : billerCode.Trim().ToUpperInvariant();
}
