using MediatR;
using Microsoft.EntityFrameworkCore;
using PayLink.AccountsWallet.Application.DTOs;
using PayLink.AccountsWallet.Domain.Entities;
using PayLink.AccountsWallet.Domain.Exceptions;
using PayLink.AccountsWallet.Application.Services;
using PayLink.AccountsWallet.Domain.Services;
using PayLink.Contracts.Data;

namespace PayLink.AccountsWallet.Application.Queries.GetWalletBalance;

/// <summary>
/// Read side: no Wallet aggregate is loaded and nothing is tracked. Only the (Type, Amount) columns
/// are projected and folded with the SAME <see cref="WalletDomainService"/> the aggregate uses.
/// (Money is persisted through a value converter, so SUM cannot run in SQL.)
/// </summary>
internal sealed class GetWalletBalanceHandler(IApplicationDbContext db, AccessGuard guard)
    : IRequestHandler<GetWalletBalanceQuery, WalletBalanceDto>
{
    public async Task<WalletBalanceDto> Handle(GetWalletBalanceQuery request, CancellationToken ct)
    {
        guard.EnsureCanReadWallet(request.WalletId); // owner or staff only

        var currency = await db.Set<Wallet>()
            .AsNoTracking()
            .Where(w => w.Id == request.WalletId)
            .Select(w => w.Currency)
            .FirstOrDefaultAsync(ct) ?? throw new WalletNotFoundException(request.WalletId);

        var rows = await db.Set<LedgerEntry>()
            .AsNoTracking()
            .Where(e => e.WalletId == request.WalletId)
            .Select(e => new { e.Type, e.Amount })
            .ToListAsync(ct);

        var balance = WalletDomainService.CalculateBalance(rows.Select(r => (r.Type, r.Amount)));
        return new WalletBalanceDto(balance.Available.Amount, balance.Held.Amount, currency);
    }
}
