using MediatR;
using PayLink.Shared;

namespace PayLink.Contracts.Payments;

public record PaymentCompletedEvent(
    Guid PaymentId,
    Guid AccountId,
    string BillerCode,
    decimal Amount,
    decimal Fee,
    DateTimeOffset OccurredAt) : INotification;

public record PaymentFailedEvent(
    Guid PaymentId,
    Guid AccountId,
    string BillerCode,
    decimal Amount,
    string Reason,
    DateTimeOffset OccurredAt) : INotification;

public record RefundApprovedEvent(
    Guid RefundRequestId,
    Guid PaymentId,
    Guid AccountId,
    decimal Amount,
    DateTimeOffset OccurredAt) : INotification;

public record PaymentUnknownEvent(
    Guid PaymentId,
    Guid AccountId,
    string BillerCode,
    decimal Amount,
    DateTimeOffset OccurredAt) : INotification;
