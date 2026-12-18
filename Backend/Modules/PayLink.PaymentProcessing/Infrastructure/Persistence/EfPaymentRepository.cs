using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Data;
using PayLink.PaymentProcessing.Domain;
using PayLink.Shared.Exceptions;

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

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            // The wallet row (optimistic Version token) was changed by a concurrent payment. Nothing was
            // written, so this is a retryable conflict, not a server error: surface it as a 409.
            throw new ConcurrentUpdateException(
                "The wallet was changed by another request. Please retry the payment.",
                ex);
        }
    }
}