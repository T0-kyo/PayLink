using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.PaymentProcessing.Domain;
using PayLink.Shared.ValueObjects;

namespace PayLink.PaymentProcessing.Infrastructure.Persistence.Configurations;

public class RefundRequestConfiguration : IEntityTypeConfiguration<RefundRequest>
{
    public void Configure(EntityTypeBuilder<RefundRequest> builder)
    {
        builder.ToTable("refund_requests");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.PaymentId).IsRequired();
        builder.Property(x => x.AccountId).IsRequired();

        builder.Property(x => x.Amount)
            .HasConversion(
                money => money.Amount,
                value => new Money(value))
            .HasColumnType("decimal(14,2)")
            .IsRequired();

        builder.Property(x => x.Reason)
            .IsRequired()
            .HasMaxLength(500);

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(x => x.ReviewerNotes).HasMaxLength(500);

        // Enforce one refund request per payment & fast lookup by status
        builder.HasIndex(x => x.PaymentId).IsUnique();
        builder.HasIndex(x => x.Status);
    }
}