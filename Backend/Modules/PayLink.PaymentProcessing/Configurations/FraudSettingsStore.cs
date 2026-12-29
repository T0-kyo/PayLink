using Microsoft.Extensions.Options;
using PayLink.Shared.Exceptions;

namespace PayLink.PaymentProcessing.Configurations;

public record FraudLimitsSnapshot(
    int MaxPaymentsPerMinute,
    decimal BasicDailyLimit,
    decimal VerifiedDailyLimit,
    string TimeZoneId);

/// <summary>
/// Thread-safe runtime store for fraud and daily limits (FR-24).
/// Seeded from <see cref="FraudSettings"/> at startup and updatable by Admin without redeploying.
/// </summary>
public sealed class FraudSettingsStore
{
    private FraudLimitsSnapshot _current;

    public FraudSettingsStore(IOptions<FraudSettings> options)
    {
        var s = options.Value;
        _current = new FraudLimitsSnapshot(
            s.MaxPaymentsPerMinute,
            s.BasicDailyLimit,
            s.VerifiedDailyLimit,
            s.TimeZoneId);
    }

    public FraudLimitsSnapshot Current => Volatile.Read(ref _current);

    public FraudLimitsSnapshot Update(int maxPaymentsPerMinute, decimal basicDailyLimit, decimal verifiedDailyLimit)
    {
        if (maxPaymentsPerMinute < 1)
            throw new DomainException("MaxPaymentsPerMinute must be at least 1.");
        if (basicDailyLimit <= 0)
            throw new DomainException("BasicDailyLimit must be greater than zero.");
        if (verifiedDailyLimit < basicDailyLimit)
            throw new DomainException("VerifiedDailyLimit must be greater than or equal to BasicDailyLimit.");

        var updated = new FraudLimitsSnapshot(
            maxPaymentsPerMinute,
            basicDailyLimit,
            verifiedDailyLimit,
            Current.TimeZoneId);

        Volatile.Write(ref _current, updated);
        return updated;
    }
}
