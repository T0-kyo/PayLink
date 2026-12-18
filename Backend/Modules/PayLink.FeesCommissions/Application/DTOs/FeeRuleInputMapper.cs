using PayLink.FeesCommissions.Domain.ValueObjects;
using PayLink.Shared.ValueObjects;

namespace PayLink.FeesCommissions.Application.DTOs;

/// <summary>The only place plain HTTP decimals are converted to <see cref="Money"/> before reaching the domain.</summary>
internal static class FeeRuleInputMapper
{
    public static FeeRuleParameters ToParameters(this FeeRuleInputDto dto) => new(
        dto.FeeType,
        dto.BaseFeeType,
        ToMoney(dto.FixedAmount),
        dto.Percentage,
        ToMoney(dto.MinimumFee),
        ToMoney(dto.TierThreshold),
        ToMoney(dto.TierBelowFee),
        ToMoney(dto.TierAboveFee),
        dto.PromotionStart,
        dto.PromotionEnd);

    private static Money? ToMoney(decimal? value) => value is null ? null : new Money(value.Value);
}
