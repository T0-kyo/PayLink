using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.AccountsWallet.Domain.Entities;

namespace PayLink.AccountsWallet.Infrastructure.Persistence.Configurations;

internal sealed class WalletConfiguration : IEntityTypeConfiguration<Wallet>
{
    public void Configure(EntityTypeBuilder<Wallet> builder)
    {
        builder.ToTable("wallets");
        builder.HasKey(w => w.Id);
        // IMPORTANT: with a client-generated Guid, ValueGeneratedNever makes EF treat entities newly added
        // to a tracked graph as INSERTs (otherwise it would guess "existing row" and issue an UPDATE).
        builder.Property(w => w.Id).ValueGeneratedNever();

        builder.Property(w => w.Currency).HasMaxLength(3).IsRequired();
        builder.Property(w => w.CreatedAt).IsRequired();

        // Optimistic concurrency (hard case #4): the domain bumps Version on every ledger append, so two
        // concurrent transactions touching the same wallet cannot both commit.
        builder.Property(w => w.Version).IsConcurrencyToken();

        // One wallet per account (the 1:1 relationship also creates the unique index).
        builder.HasOne<Account>().WithOne().HasForeignKey<Wallet>(w => w.AccountId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(w => w.Entries)
            .WithOne()
            .HasForeignKey(e => e.WalletId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(w => w.Entries).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
