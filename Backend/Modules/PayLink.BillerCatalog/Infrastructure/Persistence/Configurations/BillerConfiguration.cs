using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;
using PayLink.Shared.ValueObjects;
using PayLink.BillerCatalog.Domain;


namespace PayLink.BillerCatalog.Infrastructure.Persistence.Configurations;

public class BillerConfiguration : IEntityTypeConfiguration<Biller>
{
    public void Configure(EntityTypeBuilder<Biller> builder)
    {
        builder.ToTable("billers");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Code).IsRequired().HasMaxLength(50);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(200);
        builder.Property(x => x.ApiVersion).IsRequired().HasMaxLength(20);

        builder.Property(x => x.MinAmount)
            .HasConversion(
                money => money.Amount,
                value => new Money(value))
            .HasColumnType("decimal(14,2)")
            .IsRequired();

        builder.Property(x => x.MaxAmount)
            .HasConversion(
                money => money.Amount,
                value => new Money(value))
            .HasColumnType("decimal(14,2)")
            .IsRequired();

        builder.Property(x => x.RequiredFieldsJson)
            .HasColumnType("jsonb")
            .IsRequired();

        builder.Property(x => x.SupportsInquiry).IsRequired();
        builder.Property(x => x.SupportsReconciliation).IsRequired();
        builder.Property(x => x.Active).IsRequired();

        builder.HasIndex(x => x.Code).IsUnique();

        var seededAt = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

        builder.HasData(
            new
            {
                Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
                Code = "ELECTRO",
                Name = "Electricity",
                ApiVersion = "v1",
                MinAmount = new Money(5m),
                MaxAmount = new Money(10000m),
                RequiredFieldsJson = "[{\"name\":\"meterNumber\",\"label\":\"Meter Number\",\"required\":true}]",
                SupportsInquiry = true,
                SupportsReconciliation = true,
                Active = true,
                CreatedAt = seededAt,
                UpdatedAt = (DateTime?)null
            },
            new
            {
                Id = Guid.Parse("22222222-2222-2222-2222-222222222222"),
                Code = "AQUA",
                Name = "Water",
                ApiVersion = "v1",
                MinAmount = new Money(5m),
                MaxAmount = new Money(10000m),
                RequiredFieldsJson = "[{\"name\":\"meterNumber\",\"label\":\"Meter Number\",\"required\":true}]",
                SupportsInquiry = true,
                SupportsReconciliation = false,
                Active = true,
                CreatedAt = seededAt,
                UpdatedAt = (DateTime?)null
            },
            new
            {
                Id = Guid.Parse("33333333-3333-3333-3333-333333333333"),
                Code = "TOPUP",
                Name = "Mobile top-up",
                ApiVersion = "v1",
                MinAmount = new Money(5m),
                MaxAmount = new Money(10000m),
                RequiredFieldsJson = "[{\"name\":\"phoneNumber\",\"label\":\"Phone Number\",\"required\":true}]",
                SupportsInquiry = false,
                SupportsReconciliation = false,
                Active = true,
                CreatedAt = seededAt,
                UpdatedAt = (DateTime?)null
            },
            new
            {
                Id = Guid.Parse("44444444-4444-4444-4444-444444444444"),
                Code = "NETCO",
                Name = "Internet",
                ApiVersion = "v1",
                MinAmount = new Money(5m),
                MaxAmount = new Money(10000m),
                RequiredFieldsJson = "[{\"name\":\"accountNumber\",\"label\":\"Account Number\",\"required\":true}]",
                SupportsInquiry = false,
                SupportsReconciliation = true,
                Active = true,
                CreatedAt = seededAt,
                UpdatedAt = (DateTime?)null
            });
    }
}