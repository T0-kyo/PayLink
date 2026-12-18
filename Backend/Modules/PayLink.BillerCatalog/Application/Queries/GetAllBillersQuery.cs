using MediatR;
using Microsoft.EntityFrameworkCore;
using PayLink.BillerCatalog.Application.Mapping;
using PayLink.BillerCatalog.Domain;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Data;


namespace PayLink.BillerCatalog.Application.Queries;

public record GetAllBillersQuery : IRequest<IReadOnlyList<BillerInfo>>;

public class GetAllBillersQueryHandler(IApplicationDbContext db)
    : IRequestHandler<GetAllBillersQuery, IReadOnlyList<BillerInfo>>
{
    public async Task<IReadOnlyList<BillerInfo>> Handle(GetAllBillersQuery request, CancellationToken ct)
    {
        var billers = await db.Set<Biller>()
            .AsNoTracking()
            .OrderBy(b => b.Code)
            .ToListAsync(ct);

        return [.. billers.Select(BillerMapper.ToInfo)];
    }
}