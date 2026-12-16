using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.PaymentProcessing.Domain;
using PayLink.Shared.ValueObjects;

namespace PayLink.PaymentProcessing.Infrastructure.Persistence.Configurations;

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payments");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.AccountId).IsRequired();
        builder.Property(x => x.BillerCode).IsRequired().HasMaxLength(50);
        builder.Property(x => x.CustomerReference).IsRequired().HasMaxLength(200);

        // Convert Money Value Object <-> PostgreSQL decimal(14,2)
        builder.Property(x => x.Amount)
            .HasConversion(
                money => money.Amount,
                value => new Money(value))
            .HasColumnType("decimal(14,2)")
            .IsRequired();

        builder.Property(x => x.Fee)
            .HasConversion(
                money => money.Amount,
                value => new Money(value))
            .HasColumnType("decimal(14,2)")
            .IsRequired();

        builder.Property(x => x.BillerReference).HasMaxLength(200);

        // Store enum as readable string ("Completed", "Unknown", etc.)
        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(x => x.FailureReason).HasMaxLength(500);

        // Indexes for fast fraud queries and unknown retry polling
        builder.HasIndex(x => new { x.AccountId, x.CreatedAt });
        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => new { x.Status, x.NextRetryAt });
        builder.HasIndex(x => x.BillerReference);
    }
}