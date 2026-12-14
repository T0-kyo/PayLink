using MediatR;
using PayLink.Contracts.Idempotency;
using PayLink.PaymentProcessing.Domain;
using PayLink.Shared.ValueObjects;

namespace PayLink.PaymentProcessing.Application;

public record ProcessPaymentCommand(
    string IdempotencyKey,
    Guid AccountId,
    string BillerCode,
    string CustomerReference,
    Money Amount,
    bool IsAccountBlocked = false,
    bool IsVerified = true)
    : IRequest<Payment>, IIdempotentCommand;