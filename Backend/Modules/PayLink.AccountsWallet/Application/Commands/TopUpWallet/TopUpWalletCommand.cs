using MediatR;
using PayLink.AccountsWallet.Application.DTOs;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.Contracts.Idempotency;

namespace PayLink.AccountsWallet.Application.Commands.TopUpWallet;

/// <summary>
/// FR-4. Moves money, so it is idempotent: the HTTP "Idempotency-Key" header is the key.
/// <paramref name="CardToken"/> is required for Card; <paramref name="AgentId"/> for AgentCash.
/// </summary>
public sealed record TopUpWalletCommand(
    Guid WalletId,
    decimal Amount,
    TopUpMethod Method,
    string? CardToken,
    Guid? AgentId,
    string IdempotencyKey) : IRequest<TopUpResultDto>, IIdempotentCommand;
