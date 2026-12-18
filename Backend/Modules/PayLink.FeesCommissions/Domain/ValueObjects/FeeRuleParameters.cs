using PayLink.FeesCommissions.Domain.Enums;
using PayLink.Shared.ValueObjects;

namespace PayLink.FeesCommissions.Domain.ValueObjects;

/// <summary>
/// The configurable part of a <c>FeeRule</c>, bundled so Create and Update share one validated path.
/// Which fields are required depends on <see cref="FeeType"/> (see <c>FeeRule.Apply</c>).
/// For <c>Promotional</c> rules, <see cref="BaseFeeType"/> says which fee applies outside the promotion.
/// </summary>
public sealed record FeeRuleParameters(
    FeeType FeeType,
    FeeType? BaseFeeType = null,
    Money? FixedAmount = null,
    decimal? Percentage = null,
    Money? MinimumFee = null,
    Money? TierThreshold = null,
    Money? TierBelowFee = null,
    Money? TierAboveFee = null,
    DateTime? PromotionStart = null,
    DateTime? PromotionEnd = null);
