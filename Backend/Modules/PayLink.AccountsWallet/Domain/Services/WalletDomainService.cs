using PayLink.AccountsWallet.Domain.Enums;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;

namespace PayLink.AccountsWallet.Domain.Services;

/// <summary>The two balances of a wallet, both derived from the ledger.</summary>
public readonly record struct WalletBalanceSnapshot(Money Available, Money Held);

/// <summary>
/// Single source of truth for "balance = sum of ledger entries" (FR-5).
/// Used by <c>Wallet</c> (command side, to enforce rules) AND by the balance query handler
/// (read side, from projected rows) so both can never disagree.
/// </summary>
public static class WalletDomainService
{
    public static WalletBalanceSnapshot CalculateBalance(IEnumerable<(LedgerEntryType Type, Money Amount)> entries)
    {
        decimal available = 0m;
        decimal held = 0m;

        foreach (var (type, money) in entries)
        {
            var amount = money.Amount;
            switch (type)
            {
                case LedgerEntryType.Credit:
                case LedgerEntryType.Commission:
                    available += amount;
                    break;
                case LedgerEntryType.Hold:
                    available -= amount;
                    held += amount;
                    break;
                case LedgerEntryType.Release:
                    available += amount;
                    held -= amount;
                    break;
                case LedgerEntryType.Debit:
                    held -= amount;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(entries), type, "Unknown ledger entry type.");
            }
        }

        // Invariant: "the balance never goes negative". Reaching this means the ledger is corrupt.
        if (available < 0m || held < 0m)
            throw new DomainException("Ledger is inconsistent: a balance would be negative.");

        return new WalletBalanceSnapshot(new Money(available), new Money(held));
    }
}
