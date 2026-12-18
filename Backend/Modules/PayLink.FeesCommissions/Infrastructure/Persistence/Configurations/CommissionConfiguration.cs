using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.FeesCommissions.Domain.Entities;

namespace PayLink.FeesCommissions.Infrastructure.Persistence.Configurations;

internal sealed class CommissionConfiguration : IEntityTypeConfiguration<Commission>
{
    public void Configure(EntityTypeBuilder<Commission> builder)
    {
        builder.ToTable("commissions");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();

        // AgentId / PaymentId belong to other modules' tables: no foreign keys (table ownership rule).
        builder.Property(c => c.AgentId).IsRequired();
        builder.Property(c => c.PaymentId).IsRequired();

        var money = new MoneyConverter();
        builder.Property(c => c.ServiceFee).HasConversion(money).HasPrecision(14, 2).IsRequired();
        builder.Property(c => c.CommissionAmount).HasConversion(money).HasPrecision(14, 2).IsRequired();
        builder.Property(c => c.CreatedAt).IsRequired();

        // One commission per payment – the database-level guarantee behind "duplicate event = no-op".
        builder.HasIndex(c => c.PaymentId).IsUnique();
        builder.HasIndex(c => new { c.AgentId, c.CreatedAt });
    }
}
