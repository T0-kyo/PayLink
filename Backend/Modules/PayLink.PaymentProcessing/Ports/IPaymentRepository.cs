using PayLink.PaymentProcessing.Domain;

namespace PayLink.PaymentProcessing.Ports;

public interface IPaymentRepository
{
    Task<Payment?> GetByIdempotencyKeyAsync(string key, CancellationToken ct = default);
    Task SaveAsync(Payment payment, string idempotencyKey, CancellationToken ct = default);
}