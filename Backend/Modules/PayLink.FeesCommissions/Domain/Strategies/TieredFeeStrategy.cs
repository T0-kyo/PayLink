using PayLink.FeesCommissions.Domain.Entities;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;

namespace PayLink.FeesCommissions.Domain.Strategies;

/// <summary>"Below" fee up to AND INCLUDING the threshold, "above" fee beyond it (internet: 2 EGP up to 200, 4 above).</summary>
internal sealed class TieredFeeStrategy : IFeeStrategy
{
    public Money Calculate(Money amount, FeeRule rule, DateTime paymentDate)
    {
        var threshold = rule.TierThreshold ?? throw new DomainException($"Fee rule {rule.Id} has no TierThreshold.");
        var below = rule.TierBelowFee ?? throw new DomainException($"Fee rule {rule.Id} has no TierBelowFee.");
        var above = rule.TierAboveFee ?? throw new DomainException($"Fee rule {rule.Id} has no TierAboveFee.");

        return amount.Amount <= threshold.Amount ? below : above;
    }
}
