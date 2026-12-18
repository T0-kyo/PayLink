using PayLink.Audit.Domain;
using PayLink.Contracts.Audit;
using PayLink.Contracts.Data;

namespace PayLink.Audit.Application;

/// <summary>
/// The only implementation of <see cref="IAuditLogger"/>.
/// It adds the entry to the shared unit of work and never calls SaveChangesAsync itself: the handler
/// that owns the business change saves both together, so an audit entry can never be lost while the
/// change survives, or recorded while the change is rolled back.
/// </summary>
internal sealed class AuditLogService(IApplicationDbContext db, TimeProvider clock) : IAuditLogger
{
    public void Record(AuditRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        var entry = new AuditEntry(
            record.Action,
            record.EntityType,
            record.EntityId,
            record.ActorAccountId,
            record.ActorKind,
            record.Reason,
            record.Details,
            clock.GetUtcNow().UtcDateTime);

        db.Set<AuditEntry>().Add(entry);
    }
}
