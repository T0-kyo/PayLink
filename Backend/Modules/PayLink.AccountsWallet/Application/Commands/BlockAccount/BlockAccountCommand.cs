using MediatR;

namespace PayLink.AccountsWallet.Application.Commands.BlockAccount;

/// <summary>FR-21: support employee blocks an account.</summary>
public sealed record BlockAccountCommand(Guid AccountId, string Reason) : IRequest;
