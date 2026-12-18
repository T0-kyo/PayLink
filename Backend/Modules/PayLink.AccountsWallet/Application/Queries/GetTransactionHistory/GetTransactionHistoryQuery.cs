using MediatR;
using PayLink.AccountsWallet.Application.DTOs;

namespace PayLink.AccountsWallet.Application.Queries.GetTransactionHistory;

/// <summary>FR-3: newest first. Page / PageSize fall back to configured defaults when null.</summary>
public sealed record GetTransactionHistoryQuery(Guid WalletId, int? Page, int? PageSize)
    : IRequest<PagedResult<TransactionDto>>;
