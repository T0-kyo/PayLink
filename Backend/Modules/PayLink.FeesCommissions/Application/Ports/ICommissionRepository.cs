using PayLink.FeesCommissions.Domain.Entities;

namespace PayLink.FeesCommissions.Application.Ports;

public interface ICommissionRepository
{
    Task<bool> ExistsForPaymentAsync(Guid paymentId, CancellationToken ct);
    void Add(Commission commission);
}
