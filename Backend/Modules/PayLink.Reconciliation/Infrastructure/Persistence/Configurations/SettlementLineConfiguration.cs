using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.Reconciliation.Domain;
using PayLink.Shared.ValueObjects;

namespace PayLink.Reconciliation.Infrastructure.Persistence.Configurations;

public sealed class SettlementLineConfiguration : IEntityTypeConfiguration<SettlementLine>
{
    public void Configure(EntityTypeBuilder<SettlementLine> builder)
    {
        builder.ToTable("settlement_lines");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.SettlementFileId).IsRequired();
        builder.Property(x => x.Reference).HasMaxLength(200).IsRequired();
        builder.Property(x => x.IsPaid).IsRequired();

        // Money value object <-> decimal(14,2); null when the biller's file has no amount column.
        builder.Property(x => x.Amount)
            .HasConversion(
                money => money == null ? (decimal?)null : money.Amount,
                value => value == null ? null : new Money(value.Value))
            .HasColumnType("decimal(14,2)");

        builder.HasIndex(x => x.SettlementFileId);
        builder.HasIndex(x => x.Reference);
    }
}
