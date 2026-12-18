using MediatR;
using PayLink.AccountsWallet.Application.DTOs;

namespace PayLink.AccountsWallet.Application.Queries.GetWalletBalance;

public sealed record GetWalletBalanceQuery(Guid WalletId) : IRequest<WalletBalanceDto>;
