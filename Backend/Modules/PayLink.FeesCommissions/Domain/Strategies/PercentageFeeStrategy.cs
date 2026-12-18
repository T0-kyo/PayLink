using PayLink.FeesCommissions.Domain.Entities;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;

namespace PayLink.FeesCommissions.Domain.Strategies;

/// <summary>Percentage of the amount, rounded to 2 decimals, never below the minimum fee (mobile top-up: 1.5 %, min 1 EGP).</summary>
internal sealed class PercentageFeeStrategy : IFeeStrategy
{
    public Money Calculate(Money amount, FeeRule rule, DateTime paymentDate)
    {
        var percentage = rule.Percentage ?? throw new DomainException($"Fee rule {rule.Id} has no Percentage.");

        // decimal arithmetic only (never float/double).
        var fee = Math.Round(amount.Amount * percentage / 100m, 2, MidpointRounding.AwayFromZero);
        var minimum = rule.MinimumFee?.Amount ?? 0m;

        return new Money(Math.Max(fee, minimum));
    }
}
