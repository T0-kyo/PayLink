using MediatR;

namespace PayLink.AccountsWallet.Application.Commands.UnblockAccount;

public sealed record UnblockAccountCommand(Guid AccountId) : IRequest;
