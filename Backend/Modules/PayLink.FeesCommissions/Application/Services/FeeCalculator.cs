using PayLink.Contracts.Fees;
using PayLink.FeesCommissions.Application.Ports;
using PayLink.FeesCommissions.Domain.Exceptions;
using PayLink.FeesCommissions.Domain.Factories;
using PayLink.Shared.ValueObjects;

namespace PayLink.FeesCommissions.Application.Services;

/// <summary>
/// The synchronous port used by Payment Processing for the inquiry total (FR-8) and the payment.
/// Loads the active <c>FeeRule</c>, lets the factory pick the strategy, returns the fee as <see cref="Money"/>.
/// Read-only: it changes nothing and never saves.
/// </summary>
internal sealed class FeeCalculator(IFeeRuleRepository rules, FeeStrategyFactory factory) : IFeeCalculator
{
    public async Task<Money> CalculateAsync(
        Guid billerId, Guid serviceId, Money amount, DateTime paymentDate, CancellationToken ct = default)
    {
        var rule = await rules.GetActiveRuleAsync(billerId, serviceId, ct)
                   ?? throw new FeeRuleNotFoundException(billerId, serviceId);

        return factory.Create(rule).Calculate(amount, rule, paymentDate);
    }
}
