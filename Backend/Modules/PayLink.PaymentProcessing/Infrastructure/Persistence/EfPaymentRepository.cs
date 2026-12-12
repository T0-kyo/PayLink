using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Data;
using PayLink.PaymentProcessing.Domain;

namespace PayLink.PaymentProcessing.Infrastructure.Persistence;

public class EfPaymentRepository(IApplicationDbContext db) : IPaymentRepository
{
    public async Task<Payment?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => await db.Set<Payment>().FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task SaveAsync(Payment payment, CancellationToken ct = default)
    {
        var exists = await db.Set<Payment>().AnyAsync(p => p.Id == payment.Id, ct);
        if (!exists)
        {
            await db.Set<Payment>().AddAsync(payment, ct);
        }

        await db.SaveChangesAsync(ct);
    }
}