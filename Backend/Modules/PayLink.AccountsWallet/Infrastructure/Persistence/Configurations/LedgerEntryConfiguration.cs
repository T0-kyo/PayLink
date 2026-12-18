using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.AccountsWallet.Domain.Entities;

namespace PayLink.AccountsWallet.Infrastructure.Persistence.Configurations;

internal sealed class LedgerEntryConfiguration : IEntityTypeConfiguration<LedgerEntry>
{
    public void Configure(EntityTypeBuilder<LedgerEntry> builder)
    {
        builder.ToTable("ledger_entries");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();

        builder.Property(e => e.Type).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(e => e.Amount).HasConversion(new MoneyConverter()).HasPrecision(14, 2).IsRequired();
        builder.Property(e => e.Reference).HasMaxLength(200).IsRequired();
        builder.Property(e => e.CreatedAt).IsRequired();

        // Database-level backstop for the domain rule "a (type, reference) is written once per wallet":
        // a replayed hold / debit / commission can never be applied twice, even under a race.
        builder.HasIndex(e => new { e.WalletId, e.Type, e.Reference }).IsUnique();
        builder.HasIndex(e => new { e.WalletId, e.CreatedAt });
    }
}
