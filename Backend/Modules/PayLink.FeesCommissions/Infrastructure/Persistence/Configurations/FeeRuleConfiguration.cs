using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PayLink.FeesCommissions.Domain.Entities;
using PayLink.Shared.ValueObjects;

namespace PayLink.FeesCommissions.Infrastructure.Persistence.Configurations;

internal sealed class FeeRuleConfiguration : IEntityTypeConfiguration<FeeRule>
{
    public void Configure(EntityTypeBuilder<FeeRule> builder)
    {
        builder.ToTable("fee_rules");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();

        // BillerId / ServiceId point at tables owned by Biller Catalog: deliberately NO foreign key
        // (modules.md: a module may not touch tables it does not own).
        builder.Property(r => r.BillerId).IsRequired();
        builder.Property(r => r.BillerCode).HasMaxLength(50);

        builder.Property(r => r.FeeType).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(r => r.BaseFeeType).HasConversion<string>().HasMaxLength(20);

        var nullableMoney = new ValueConverter<Money?, decimal?>(
            m => m == null ? null : m.Amount,
            v => v == null ? null : new Money(v.Value));

        builder.Property(r => r.FixedAmount).HasConversion(nullableMoney).HasPrecision(14, 2);
        builder.Property(r => r.MinimumFee).HasConversion(nullableMoney).HasPrecision(14, 2);
        builder.Property(r => r.TierThreshold).HasConversion(nullableMoney).HasPrecision(14, 2);
        builder.Property(r => r.TierBelowFee).HasConversion(nullableMoney).HasPrecision(14, 2);
        builder.Property(r => r.TierAboveFee).HasConversion(nullableMoney).HasPrecision(14, 2);
        builder.Property(r => r.Percentage).HasPrecision(7, 4);

        builder.Property(r => r.IsActive).IsRequired();
        builder.Property(r => r.CreatedAt).IsRequired();
        builder.Property(r => r.UpdatedAt);

        builder.HasIndex(r => new { r.BillerId, r.ServiceId, r.IsActive });
        builder.HasIndex(r => new { r.BillerCode, r.ServiceId, r.IsActive });
    }
}
