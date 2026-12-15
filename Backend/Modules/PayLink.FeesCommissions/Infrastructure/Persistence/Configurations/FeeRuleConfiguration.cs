using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.FeesCommissions.Domain.Entities;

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

        builder.Property(r => r.FeeType).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(r => r.BaseFeeType).HasConversion<string>().HasMaxLength(20);

        var money = new MoneyConverter();
        builder.Property(r => r.FixedAmount).HasConversion(money).HasPrecision(18, 2);
        builder.Property(r => r.MinimumFee).HasConversion(money).HasPrecision(18, 2);
        builder.Property(r => r.TierThreshold).HasConversion(money).HasPrecision(18, 2);
        builder.Property(r => r.TierBelowFee).HasConversion(money).HasPrecision(18, 2);
        builder.Property(r => r.TierAboveFee).HasConversion(money).HasPrecision(18, 2);
        builder.Property(r => r.Percentage).HasPrecision(7, 4);

        builder.Property(r => r.IsActive).IsRequired();
        builder.Property(r => r.CreatedAt).IsRequired();

        builder.HasIndex(r => new { r.BillerId, r.ServiceId, r.IsActive });
    }
}
