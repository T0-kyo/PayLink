using PayLink.Shared.Entities;
using PayLink.Shared.Exceptions;

namespace PayLink.Audit.Domain;

/// <summary>
/// Append-only audit record (FR-25): who, when, what, to which entity and why.
/// There is deliberately no method that changes an entry after it is written, and the module exposes
/// no update or delete endpoint: the only way to change the past is to append a new entry.
/// </summary>
public class AuditEntry : BaseEntity
{
    public const int MaxActionLength = 60;
    public const int MaxEntityTypeLength = 60;
    public const int MaxActorKindLength = 20;
    public const int MaxReasonLength = 500;

    public string Action { get; private set; } = string.Empty;
    public string EntityType { get; private set; } = string.Empty;
    public Guid? EntityId { get; private set; }
    public Guid? ActorAccountId { get; private set; }
    public string ActorKind { get; private set; } = string.Empty;
    public string? Reason { get; private set; }
    public string? Details { get; private set; }
    public DateTime OccurredAt { get; private set; }

    private AuditEntry() { } // EF Core

    public AuditEntry(
        string action,
        string entityType,
        Guid? entityId,
        Guid? actorAccountId,
        string actorKind,
        string? reason,
        string? details,
        DateTime occurredAtUtc)
    {
        if (string.IsNullOrWhiteSpace(action))
            throw new DomainException("Audit action is required.");
        if (string.IsNullOrWhiteSpace(entityType))
            throw new DomainException("Audit entity type is required.");
        if (string.IsNullOrWhiteSpace(actorKind))
            throw new DomainException("Audit actor kind is required.");

        Action = TruncateRequired(action.Trim(), MaxActionLength);
        EntityType = TruncateRequired(entityType.Trim(), MaxEntityTypeLength);
        EntityId = entityId;
        ActorAccountId = actorAccountId;
        ActorKind = TruncateRequired(actorKind.Trim(), MaxActorKindLength);
        Reason = Truncate(reason?.Trim(), MaxReasonLength);
        Details = details;
        OccurredAt = occurredAtUtc;
    }

    private static string TruncateRequired(string value, int max) =>
        value.Length <= max ? value : value[..max];

    private static string? Truncate(string? value, int max) =>
        value is null || value.Length <= max ? value : value[..max];
}
