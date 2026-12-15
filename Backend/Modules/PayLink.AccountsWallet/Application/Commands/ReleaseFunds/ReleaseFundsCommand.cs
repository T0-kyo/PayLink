using MediatR;
using PayLink.Contracts.Idempotency;
using PayLink.Shared.ValueObjects;

namespace PayLink.AccountsWallet.Application.Commands.ReleaseFunds;

/// <summary>Internal: returns held money to the available balance (payment failed / cancelled).</summary>
public sealed record ReleaseFundsCommand(Guid WalletId, Money Amount, string Reference) : IRequest, IIdempotentCommand
{
    public string IdempotencyKey => $"wallet:release:{WalletId}:{Reference}";
}
