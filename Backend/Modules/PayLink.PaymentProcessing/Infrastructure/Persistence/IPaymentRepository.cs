using PayLink.PaymentProcessing.Domain;

namespace PayLink.PaymentProcessing.Infrastructure.Persistence;

public interface IPaymentRepository
{
    Task<Payment?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task SaveAsync(Payment payment, CancellationToken ct = default);
}