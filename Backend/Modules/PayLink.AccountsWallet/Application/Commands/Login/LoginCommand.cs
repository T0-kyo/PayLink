using MediatR;
using PayLink.AccountsWallet.Application.DTOs;

namespace PayLink.AccountsWallet.Application.Commands.Login;

/// <summary>Step 1 of the payment story: "login". Returns a signed access token.</summary>
public sealed record LoginCommand(string Phone, string Password) : IRequest<LoginResultDto>;
