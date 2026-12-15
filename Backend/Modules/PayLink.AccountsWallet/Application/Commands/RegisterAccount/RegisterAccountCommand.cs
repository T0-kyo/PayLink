using MediatR;
using PayLink.AccountsWallet.Domain.Enums;

namespace PayLink.AccountsWallet.Application.Commands.RegisterAccount;

/// <summary>FR-1. Returns the new account id.</summary>
public sealed record RegisterAccountCommand(string Phone, string Name, AccountType Type) : IRequest<Guid>;
