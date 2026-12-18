using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.Reconciliation.Domain;
using PayLink.Shared.ValueObjects;

namespace PayLink.Reconciliation.Infrastructure.Persistence.Configurations;

public sealed class ReconciliationItemConfiguration : IEntityTypeConfiguration<ReconciliationItem>
{
    public void Configure(EntityTypeBuilder<ReconciliationItem> builder)
    {
        builder.ToTable("reconciliation_items");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.SettlementFileId).IsRequired();
        builder.Property(x => x.Reference).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Kind).HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(x => x.IsDiscrepancy).IsRequired();
        builder.Property(x => x.Detail).HasMaxLength(500).IsRequired();

        builder.Property(x => x.Amount)
            .HasConversion(
                money => money == null ? (decimal?)null : money.Amount,
                value => value == null ? null : new Money(value.Value))
            .HasColumnType("decimal(14,2)");

        // Support opens the report by day and looks at the flagged rows first.
        builder.HasIndex(x => new { x.SettlementFileId, x.IsDiscrepancy });
        builder.HasIndex(x => x.PaymentId);
    }
}
