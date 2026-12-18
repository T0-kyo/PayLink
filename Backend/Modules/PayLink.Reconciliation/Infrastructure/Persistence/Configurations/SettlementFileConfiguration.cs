using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.Reconciliation.Domain;

namespace PayLink.Reconciliation.Infrastructure.Persistence.Configurations;

public sealed class SettlementFileConfiguration : IEntityTypeConfiguration<SettlementFile>
{
    public void Configure(EntityTypeBuilder<SettlementFile> builder)
    {
        builder.ToTable("settlement_files");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.BillerCode).HasMaxLength(50).IsRequired();
        builder.Property(x => x.BusinessDate).HasColumnType("date").IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.ErrorMessage).HasMaxLength(2000);
        builder.Property(x => x.ReceivedAt).IsRequired();

        // One file per biller per business day; used to skip a day that already reconciled.
        builder.HasIndex(x => new { x.BillerCode, x.BusinessDate }).IsUnique();
    }
}
