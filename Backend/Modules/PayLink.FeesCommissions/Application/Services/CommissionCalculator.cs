using Microsoft.Extensions.Options;
using PayLink.FeesCommissions.Application.Settings;
using PayLink.Shared.ValueObjects;

namespace PayLink.FeesCommissions.Application.Services;

/// <summary>Agent commission = configured share (40 %) of the service fee, rounded to 2 decimals.</summary>
internal sealed class CommissionCalculator(IOptions<FeesCommissionsSettings> options)
{
    public Money Calculate(Money serviceFee)
        => new(Math.Round(serviceFee.Amount * options.Value.CommissionRate, 2, MidpointRounding.AwayFromZero));
}
