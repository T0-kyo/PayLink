using PayLink.AccountsWallet.Domain.Enums;
using PayLink.Shared.Entities;
using PayLink.Shared.ValueObjects;

namespace PayLink.AccountsWallet.Domain.Entities;

/// <summary>
/// Immutable record of one money movement (FR-5). There are no setters and no update
/// methods: corrections are made by appending a new, opposite entry – never by editing.
/// Only <see cref="Wallet"/> can create entries, so every entry passes the wallet's rules.
/// </summary>
public sealed class LedgerEntry : BaseEntity
{
    private LedgerEntry()
    {
        // Required by EF Core.
        Amount = default!;
        Reference = string.Empty;
    }

    public Guid WalletId { get; private set; }
    public LedgerEntryType Type { get; private set; }
    public Money Amount { get; private set; }
    public string Reference { get; private set; }
    public DateTime CreatedAt { get; private set; }

    internal static LedgerEntry Create(Guid walletId, LedgerEntryType type, Money amount, string reference, DateTime utcNow)
        => new()
        {
            Id = Guid.NewGuid(),
            WalletId = walletId,
            Type = type,
            Amount = amount,
            Reference = reference,
            CreatedAt = utcNow
        };
}
