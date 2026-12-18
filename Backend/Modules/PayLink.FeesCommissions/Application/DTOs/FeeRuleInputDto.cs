using System.Text.Json.Serialization;
using PayLink.FeesCommissions.Domain.Enums;

namespace PayLink.FeesCommissions.Application.DTOs;

/// <summary>The editable part of a fee rule, as received from the admin API (plain decimals at the HTTP edge).</summary>
public sealed record FeeRuleInputDto(
    [property: JsonConverter(typeof(JsonStringEnumConverter))] FeeType FeeType,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] FeeType? BaseFeeType,
    decimal? FixedAmount,
    decimal? Percentage,
    decimal? MinimumFee,
    decimal? TierThreshold,
    decimal? TierBelowFee,
    decimal? TierAboveFee,
    DateTime? PromotionStart,
    DateTime? PromotionEnd);
