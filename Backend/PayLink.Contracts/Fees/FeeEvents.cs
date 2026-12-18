using MediatR;

namespace PayLink.Contracts.Fees;

/// <summary>FR-24 / FR-25: published through the outbox when an admin creates a fee rule.</summary>
public sealed record FeeRuleCreatedEvent(
    Guid FeeRuleId, Guid BillerId, Guid? ServiceId, string? BillerCode, string FeeType, DateTime OccurredAt) : INotification;

/// <summary>FR-24 / FR-25: published through the outbox when an admin updates or toggles a fee rule.</summary>
public sealed record FeeRuleUpdatedEvent(
    Guid FeeRuleId, Guid BillerId, Guid? ServiceId, string? BillerCode, string FeeType, bool IsActive, DateTime OccurredAt) : INotification;
