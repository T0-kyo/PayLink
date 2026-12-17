using MediatR;
using PayLink.AccountsWallet.Domain.Enums;

namespace PayLink.AccountsWallet.Application.Commands.RegisterAccount;

/// <summary>
/// FR-1. Returns the new account id.
/// SECURITY: the anonymous endpoint always sends <see cref="AccountType.Customer"/>; any other type
/// (Agent / Support / Admin) is only reachable through the Admin-only endpoint.
/// </summary>
public sealed record RegisterAccountCommand(string Phone, string Name, string Password, AccountType Type) : IRequest<Guid>;
