using MediatR;
using PayLink.Contracts.Idempotency;


namespace PayLink.BillerIntegration.Application;

public record ProcessBillerCallbackCommand(
    string EventId,
    string PaymentReference,
    string? ExternalReference,
    string Status,
    string? FailureReason = null) : IRequest<bool>, IIdempotentCommand
{
    public string IdempotencyKey => EventId;
}