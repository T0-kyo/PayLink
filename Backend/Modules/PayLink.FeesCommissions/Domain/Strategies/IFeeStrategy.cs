using PayLink.FeesCommissions.Domain.Entities;
using PayLink.Shared.ValueObjects;

namespace PayLink.FeesCommissions.Domain.Strategies;

/// <summary>
/// STRATEGY pattern. Problem: four fee algorithms (fixed, percentage, tiered, promotional) that
/// finance changes often – an if/else chain in <c>FeeCalculator</c> would be edited for every new rule type.
/// Adding a fee type = one new class + one case in <c>FeeStrategyFactory</c>.
/// </summary>
internal interface IFeeStrategy
{
    Money Calculate(Money amount, FeeRule rule, DateTime paymentDate);
}
