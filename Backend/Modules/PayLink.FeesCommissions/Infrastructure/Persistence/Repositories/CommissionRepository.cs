using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Data;
using PayLink.FeesCommissions.Application.Ports;
using PayLink.FeesCommissions.Domain.Entities;

namespace PayLink.FeesCommissions.Infrastructure.Persistence.Repositories;

internal sealed class CommissionRepository(IApplicationDbContext db) : ICommissionRepository
{
    public Task<bool> ExistsForPaymentAsync(Guid paymentId, CancellationToken ct)
        => db.Set<Commission>().AsNoTracking().AnyAsync(c => c.PaymentId == paymentId, ct);

    public void Add(Commission commission) => db.Set<Commission>().Add(commission);
}
