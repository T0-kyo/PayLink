using MediatR;
using PayLink.AccountsWallet.Application.DTOs;

namespace PayLink.AccountsWallet.Application.Queries.GetAccount;

public sealed record GetAccountQuery(Guid AccountId) : IRequest<AccountDto>;
