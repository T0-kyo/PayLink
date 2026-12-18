using MediatR;
using Microsoft.EntityFrameworkCore;
using PayLink.BillerCatalog.Application.Mapping;
using PayLink.BillerCatalog.Domain;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Data;


namespace PayLink.BillerCatalog.Application.Queries;

public record GetActiveBillersQuery : IRequest<IReadOnlyList<BillerInfo>>;

public class GetActiveBillersQueryHandler(IApplicationDbContext db)
    : IRequestHandler<GetActiveBillersQuery, IReadOnlyList<BillerInfo>>
{
    public async Task<IReadOnlyList<BillerInfo>> Handle(GetActiveBillersQuery request, CancellationToken ct)
    {
        var billers = await db.Set<Biller>()
            .AsNoTracking()
            .Where(b => b.Active)
            .OrderBy(b => b.Code)
            .ToListAsync(ct);

        return [.. billers.Select(BillerMapper.ToInfo)];
    }
}