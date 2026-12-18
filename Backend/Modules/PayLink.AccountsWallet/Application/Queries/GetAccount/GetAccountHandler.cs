using MediatR;
using Microsoft.EntityFrameworkCore;
using PayLink.AccountsWallet.Application.DTOs;
using PayLink.AccountsWallet.Application.Services;
using PayLink.AccountsWallet.Domain.Entities;
using PayLink.Contracts.Data;
using PayLink.Shared.Exceptions;

namespace PayLink.AccountsWallet.Application.Queries.GetAccount;

internal sealed class GetAccountHandler(IApplicationDbContext db, AccessGuard guard) : IRequestHandler<GetAccountQuery, AccountDto>
{
    public async Task<AccountDto> Handle(GetAccountQuery request, CancellationToken ct)
    {
        guard.EnsureCanReadAccount(request.AccountId); // the account itself or staff only

        var row = await db.Set<Account>()
            .AsNoTracking()
            .Where(a => a.Id == request.AccountId)
            .Join(db.Set<Wallet>().AsNoTracking(), a => a.Id, w => w.AccountId, (a, w) => new
            {
                a.Id,
                WalletId = w.Id,
                a.Phone,
                a.Name,
                a.Type,
                a.VerificationLevel,
                a.IsBlocked
            })
            .FirstOrDefaultAsync(ct);

        return row is null
            ? throw new NotFoundException($"Account {request.AccountId} was not found.")
            : new AccountDto(row.Id, row.WalletId, row.Phone, row.Name, row.Type, row.VerificationLevel, row.IsBlocked);
    }
}
