namespace PayLink.Api.Modules.PaymentProcessing.Ports;

public record PaymentCompletedEvent(Guid PaymentId, Guid AccountId, string BillerCode, decimal Amount, decimal Fee, DateTimeOffset OccurredAt);
public record PaymentFailedEvent(Guid PaymentId, Guid AccountId, string BillerCode, decimal Amount, string Reason, DateTimeOffset OccurredAt);

public interface IEventPublisher
{
    Task PublishCompletedAsync(PaymentCompletedEvent evt, CancellationToken ct = default);
    Task PublishFailedAsync(PaymentFailedEvent evt, CancellationToken ct = default);
}