using MediatR;
using PayLink.Contracts.Idempotency;
using PayLink.Shared.ValueObjects;

namespace PayLink.PaymentProcessing.Application;

public record ProcessPaymentCommand(
    string IdempotencyKey,
    Guid AccountId,
    string BillerCode,
    string CustomerReference,
    Money Amount)
    : IRequest<ProcessPaymentResult>, IIdempotentCommand;
