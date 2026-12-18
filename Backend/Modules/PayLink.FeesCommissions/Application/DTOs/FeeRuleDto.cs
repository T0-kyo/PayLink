using System.Text.Json.Serialization;
using PayLink.FeesCommissions.Domain.Enums;

namespace PayLink.FeesCommissions.Application.DTOs;

public sealed record FeeRuleDto(
    Guid Id,
    Guid BillerId,
    Guid? ServiceId,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] FeeType FeeType,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] FeeType? BaseFeeType,
    decimal? FixedAmount,
    decimal? Percentage,
    decimal? MinimumFee,
    decimal? TierThreshold,
    decimal? TierBelowFee,
    decimal? TierAboveFee,
    DateTime? PromotionStart,
    DateTime? PromotionEnd,
    bool IsActive,
    string? BillerCode = null);
