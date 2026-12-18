using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PayLink.Shared.ValueObjects;

namespace PayLink.FeesCommissions.Infrastructure.Persistence;

/// <summary>Persists the <see cref="Money"/> value object as an exact SQL decimal – never float/double.</summary>
internal sealed class MoneyConverter : ValueConverter<Money, decimal>
{
    public MoneyConverter() : base(money => money.Amount, value => new Money(value))
    {
    }
}
