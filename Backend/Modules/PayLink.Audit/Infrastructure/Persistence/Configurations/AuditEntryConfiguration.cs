using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.Audit.Domain;

namespace PayLink.Audit.Infrastructure.Persistence.Configurations;

public sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("audit_entries");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.Action).HasMaxLength(AuditEntry.MaxActionLength).IsRequired();
        builder.Property(x => x.EntityType).HasMaxLength(AuditEntry.MaxEntityTypeLength).IsRequired();
        builder.Property(x => x.ActorKind).HasMaxLength(AuditEntry.MaxActorKindLength).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(AuditEntry.MaxReasonLength);
        builder.Property(x => x.Details).HasColumnType("jsonb");
        builder.Property(x => x.OccurredAt).IsRequired();

        // Support looks entries up by entity ("everything that happened to this payment") and by actor.
        builder.HasIndex(x => new { x.EntityType, x.EntityId });
        builder.HasIndex(x => x.OccurredAt);
        builder.HasIndex(x => x.ActorAccountId);
    }
}
