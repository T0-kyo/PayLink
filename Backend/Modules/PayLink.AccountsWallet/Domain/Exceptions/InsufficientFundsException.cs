using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;

namespace PayLink.AccountsWallet.Domain.Exceptions;

/// <summary>Business rule violation → HTTP 400 (DomainException).</summary>
public sealed class InsufficientFundsException : DomainException
{
    public InsufficientFundsException(Guid walletId, Money requested, Money available)
        : base(FormattableString.Invariant(
            $"Insufficient funds in wallet {walletId}: requested {requested.Amount:0.00}, available {available.Amount:0.00}."))
    {
    }
}
