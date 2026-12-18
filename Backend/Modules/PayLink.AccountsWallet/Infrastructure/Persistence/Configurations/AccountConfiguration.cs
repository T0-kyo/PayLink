using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.AccountsWallet.Domain.Entities;

namespace PayLink.AccountsWallet.Infrastructure.Persistence.Configurations;

internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.ToTable("accounts");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever(); // ids are generated in the domain

        builder.Property(a => a.Phone).HasMaxLength(20).IsRequired();
        builder.Property(a => a.Name).HasMaxLength(200).IsRequired();
        builder.Property(a => a.PasswordHash).HasMaxLength(256).IsRequired();
        builder.Property(a => a.Type).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(a => a.VerificationLevel).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(a => a.VerifiedAt);
        builder.Property(a => a.IsBlocked).IsRequired();
        builder.Property(a => a.BlockReason).HasMaxLength(500);
        builder.Property(a => a.BlockedAt);
        builder.Property(a => a.CreatedAt).IsRequired();
        builder.Property(a => a.UpdatedAt);

        builder.HasIndex(a => a.Phone).IsUnique(); // race-proof duplicate-registration guard
    }
}
