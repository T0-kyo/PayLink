using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PayLink.AccountsWallet.Application.DTOs;
using PayLink.AccountsWallet.Application.Services;
using PayLink.AccountsWallet.Application.Settings;
using PayLink.AccountsWallet.Domain.Entities;
using PayLink.AccountsWallet.Domain.Exceptions;
using PayLink.Contracts.Data;

namespace PayLink.AccountsWallet.Application.Queries.GetTransactionHistory;

internal sealed class GetTransactionHistoryHandler(
    IApplicationDbContext db, IOptions<AccountsWalletSettings> options, AccessGuard guard)
    : IRequestHandler<GetTransactionHistoryQuery, PagedResult<TransactionDto>>
{
    public async Task<PagedResult<TransactionDto>> Handle(GetTransactionHistoryQuery request, CancellationToken ct)
    {
        guard.EnsureCanReadWallet(request.WalletId); // owner or staff only

        var settings = options.Value;

        var exists = await db.Set<Wallet>().AsNoTracking().AnyAsync(w => w.Id == request.WalletId, ct);
        if (!exists)
            throw new WalletNotFoundException(request.WalletId);

        var page = Math.Max(request.Page ?? 1, 1);
        var pageSize = Math.Clamp(request.PageSize ?? settings.DefaultPageSize, 1, settings.MaxPageSize);

        var query = db.Set<LedgerEntry>().AsNoTracking().Where(e => e.WalletId == request.WalletId);

        var total = await query.CountAsync(ct);

        var rows = await query
            .OrderByDescending(e => e.CreatedAt)
            .ThenByDescending(e => e.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(e => new { e.Id, e.Type, e.Amount, e.Reference, e.CreatedAt })
            .ToListAsync(ct);

        var items = rows
            .Select(r => new TransactionDto(r.Id, r.Type, r.Amount.Amount, r.Reference, r.CreatedAt))
            .ToList();

        return new PagedResult<TransactionDto>(items, page, pageSize, total);
    }
}
