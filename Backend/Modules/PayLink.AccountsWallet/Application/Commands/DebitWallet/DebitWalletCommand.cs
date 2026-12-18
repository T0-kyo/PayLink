using MediatR;
using PayLink.Contracts.Idempotency;
using PayLink.Shared.ValueObjects;

namespace PayLink.AccountsWallet.Application.Commands.DebitWallet;

/// <summary>Internal: turns an existing hold into a final charge (payment confirmed).</summary>
public sealed record DebitWalletCommand(Guid WalletId, Money Amount, string Reference) : IRequest, IIdempotentCommand
{
    public string IdempotencyKey => $"wallet:debit:{WalletId}:{Reference}";
}
