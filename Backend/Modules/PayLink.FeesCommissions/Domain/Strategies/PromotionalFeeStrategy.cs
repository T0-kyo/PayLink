using PayLink.FeesCommissions.Domain.Entities;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;

namespace PayLink.FeesCommissions.Domain.Strategies;

/// <summary>
/// DECORATOR over another <see cref="IFeeStrategy"/>: fee is 0 while the promotion is running
/// (start and end inclusive), otherwise the wrapped strategy decides. The promotion dates are data on the rule.
/// </summary>
internal sealed class PromotionalFeeStrategy(IFeeStrategy inner) : IFeeStrategy
{
    public Money Calculate(Money amount, FeeRule rule, DateTime paymentDate)
    {
        var start = rule.PromotionStart ?? throw new DomainException($"Fee rule {rule.Id} has no PromotionStart.");
        var end = rule.PromotionEnd ?? throw new DomainException($"Fee rule {rule.Id} has no PromotionEnd.");

        return paymentDate >= start && paymentDate <= end
            ? new Money(0m)
            : inner.Calculate(amount, rule, paymentDate);
    }
}
