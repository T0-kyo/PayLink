using MediatR;
using PayLink.AccountsWallet.Application.DTOs;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.Contracts.Idempotency;

namespace PayLink.AccountsWallet.Application.Commands.TopUpWallet;

/// <summary>
/// FR-4. Moves money, so it is idempotent: the HTTP "Idempotency-Key" header is the key.
/// There is deliberately NO agent id here: for AgentCash the agent is the authenticated caller (from the token).
/// <paramref name="CardToken"/> is required for Card.
/// </summary>
public sealed record TopUpWalletCommand(
    Guid WalletId,
    decimal Amount,
    TopUpMethod Method,
    string? CardToken,
    string RequestKey) : IRequest<TopUpResultDto>, IIdempotentCommand
{
    public string IdempotencyKey => $"topup:{WalletId:N}:{RequestKey}";
}
