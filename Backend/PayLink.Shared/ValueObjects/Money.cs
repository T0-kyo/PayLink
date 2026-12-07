using PayLink.Shared.Exceptions;


namespace PayLink.Shared.ValueObjects;

public record Money
{
    public decimal Amount { get; }

    public Money(decimal amount)
    {
        if (amount < 0)
            throw new DomainException("Money amount cannot be negative.");

        Amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
    }

    public static Money operator +(Money a, Money b) => new(a.Amount + b.Amount);
    public static Money operator -(Money a, Money b) => new(a.Amount - b.Amount);

    public static implicit operator decimal(Money money) => money.Amount;
    public static implicit operator Money(decimal amount) => new(amount);
    
    public override string ToString() => $"{Amount:F2} EGP";
}