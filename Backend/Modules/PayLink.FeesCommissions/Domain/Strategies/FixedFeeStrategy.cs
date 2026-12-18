using PayLink.FeesCommissions.Domain.Entities;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;

namespace PayLink.FeesCommissions.Domain.Strategies;

/// <summary>Same fee whatever the amount (electricity and water: 2.50 EGP).</summary>
internal sealed class FixedFeeStrategy : IFeeStrategy
{
    public Money Calculate(Money amount, FeeRule rule, DateTime paymentDate)
        => rule.FixedAmount ?? throw new DomainException($"Fee rule {rule.Id} has no FixedAmount.");
}
