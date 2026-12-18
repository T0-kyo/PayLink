using PayLink.FeesCommissions.Domain.Entities;
using PayLink.FeesCommissions.Domain.Enums;
using PayLink.FeesCommissions.Domain.Strategies;
using PayLink.Shared.Exceptions;

namespace PayLink.FeesCommissions.Domain.Factories;

/// <summary>
/// FACTORY pattern: the one place that knows how to turn a <see cref="FeeRule"/> into the right
/// <see cref="IFeeStrategy"/>. A promotional rule becomes the decorator wrapped around its base strategy.
/// </summary>
internal sealed class FeeStrategyFactory
{
    private static readonly FixedFeeStrategy Fixed = new();
    private static readonly PercentageFeeStrategy Percentage = new();
    private static readonly TieredFeeStrategy Tiered = new();

    public IFeeStrategy Create(FeeRule rule)
    {
        if (rule.FeeType != FeeType.Promotional)
            return ForBase(rule.FeeType);

        var baseType = rule.BaseFeeType
                       ?? throw new DomainException($"Promotional fee rule {rule.Id} has no BaseFeeType.");

        return new PromotionalFeeStrategy(ForBase(baseType));
    }

    private static IFeeStrategy ForBase(FeeType type) => type switch
    {
        FeeType.Fixed => Fixed,
        FeeType.Percentage => Percentage,
        FeeType.Tiered => Tiered,
        _ => throw new DomainException($"Fee type '{type}' cannot be used as a base fee strategy.")
    };
}
