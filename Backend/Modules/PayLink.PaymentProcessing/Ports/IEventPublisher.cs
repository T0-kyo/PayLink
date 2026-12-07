namespace PayLink.Contracts.Payments;

public interface IEventPublisher
{
    Task PublishCompletedAsync(PaymentCompletedEvent evt, CancellationToken ct = default);
    Task PublishFailedAsync(PaymentFailedEvent evt, CancellationToken ct = default);
}