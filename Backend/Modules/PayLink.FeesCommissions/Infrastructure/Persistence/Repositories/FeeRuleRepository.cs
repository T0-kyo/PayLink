using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Data;
using PayLink.FeesCommissions.Application.Ports;
using PayLink.FeesCommissions.Domain.Entities;

namespace PayLink.FeesCommissions.Infrastructure.Persistence.Repositories;

internal sealed class FeeRuleRepository(IApplicationDbContext db) : IFeeRuleRepository
{
    public Task<FeeRule?> GetByIdAsync(Guid feeRuleId, CancellationToken ct)
        => db.Set<FeeRule>().FirstOrDefaultAsync(r => r.Id == feeRuleId, ct);

    public Task<FeeRule?> GetActiveRuleAsync(Guid billerId, Guid serviceId, CancellationToken ct)
        => db.Set<FeeRule>()
            .AsNoTracking() // read-only lookup used by the fee calculation
            .Where(r => r.IsActive && r.BillerId == billerId && (r.ServiceId == serviceId || r.ServiceId == null))
            .OrderBy(r => r.ServiceId == null ? 1 : 0) // the service-specific rule beats the biller-wide one
            .FirstOrDefaultAsync(ct);

    public Task<bool> ActiveRuleExistsAsync(Guid billerId, Guid? serviceId, Guid? excludingRuleId, CancellationToken ct)
        => db.Set<FeeRule>().AnyAsync(
            r => r.IsActive
                 && r.BillerId == billerId
                 && r.ServiceId == serviceId
                 && (excludingRuleId == null || r.Id != excludingRuleId),
            ct);

    public void Add(FeeRule rule) => db.Set<FeeRule>().Add(rule);
}
