using PayLink.AccountsWallet.Domain.Enums;
using PayLink.AccountsWallet.Domain.Exceptions;
using PayLink.AccountsWallet.Domain.Services;
using PayLink.Shared.Entities;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;

namespace PayLink.AccountsWallet.Domain.Entities;

/// <summary>
/// Aggregate root that owns the ledger. Balances are NEVER stored – they are computed from
/// <see cref="Entries"/> (FR-5). All money rules live here:
/// <list type="bullet">
/// <item>Hold needs enough AVAILABLE funds, so the balance can never go negative.</item>
/// <item>Release / Debit must match the outstanding hold of the same reference exactly.</item>
/// <item>A (type, reference) pair can be written once – a replayed call is rejected, never double-applied.</item>
/// <item><see cref="Version"/> is an optimistic-concurrency token: two payments racing on the same
/// wallet cannot both commit (hard case #4) – the loser's SaveChanges fails and nothing is saved.</item>
/// </list>
/// </summary>
public sealed class Wallet : BaseEntity
{
    private readonly List<LedgerEntry> _entries = new();

    private Wallet()
    {
        // Required by EF Core.
        Currency = string.Empty;
    }

    public Guid AccountId { get; private set; }
    public string Currency { get; private set; }
    public DateTime CreatedAt { get; private set; }

    /// <summary>Concurrency token – bumped on every ledger append so EF issues a guarded UPDATE.</summary>
    public long Version { get; private set; }

    public IReadOnlyCollection<LedgerEntry> Entries => _entries.AsReadOnly();

    public WalletBalanceSnapshot Balance
        => WalletDomainService.CalculateBalance(_entries.Select(e => (e.Type, e.Amount)));

    public Money Available => Balance.Available;
    public Money Held => Balance.Held;

    public static Wallet Create(Guid accountId, string currency, DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(currency))
            throw new DomainException("Wallet currency is required.");

        return new Wallet
        {
            Id = Guid.NewGuid(),
            AccountId = accountId,
            Currency = currency.Trim().ToUpperInvariant(),
            CreatedAt = utcNow
        };
    }

    /// <summary>Adds money (top-up, refund of a completed payment, ...). Available +amount.</summary>
    public LedgerEntry Credit(Money amount, string reference, DateTime utcNow)
        => Append(LedgerEntryType.Credit, amount, reference, utcNow);

    /// <summary>Agent commission (FR-17). Same balance effect as Credit but kept distinguishable in the ledger.</summary>
    public LedgerEntry CreditCommission(Money amount, string reference, DateTime utcNow)
        => Append(LedgerEntryType.Commission, amount, reference, utcNow);

    /// <summary>Reserves funds for a payment: available −amount, held +amount.</summary>
    public LedgerEntry Hold(Money amount, string reference, DateTime utcNow)
    {
        EnsureCanAppend(LedgerEntryType.Hold, amount, reference);

        var available = Available;
        if (available.Amount < amount.Amount)
            throw new InsufficientFundsException(Id, amount, available);

        return Append(LedgerEntryType.Hold, amount, reference, utcNow);
    }

    /// <summary>Payment failed → money goes back: held −amount, available +amount.</summary>
    public LedgerEntry Release(Money amount, string reference, DateTime utcNow)
    {
        EnsureCanAppend(LedgerEntryType.Release, amount, reference);
        EnsureMatchesOutstandingHold(amount, reference);
        return Append(LedgerEntryType.Release, amount, reference, utcNow);
    }

    /// <summary>Payment confirmed → the hold becomes a final charge: held −amount.</summary>
    public LedgerEntry Debit(Money amount, string reference, DateTime utcNow)
    {
        EnsureCanAppend(LedgerEntryType.Debit, amount, reference);
        EnsureMatchesOutstandingHold(amount, reference);
        return Append(LedgerEntryType.Debit, amount, reference, utcNow);
    }

    /// <summary>Amount still reserved under <paramref name="reference"/> (held − released − debited).</summary>
    public Money OutstandingHold(string reference)
        => new(OutstandingHoldAmount(reference));

    private decimal OutstandingHoldAmount(string reference)
    {
        decimal outstanding = 0m;
        foreach (var e in _entries.Where(e => e.Reference == reference))
        {
            outstanding += e.Type switch
            {
                LedgerEntryType.Hold => e.Amount.Amount,
                LedgerEntryType.Release => -e.Amount.Amount,
                LedgerEntryType.Debit => -e.Amount.Amount,
                _ => 0m
            };
        }

        return outstanding;
    }

    private void EnsureMatchesOutstandingHold(Money amount, string reference)
    {
        var outstanding = OutstandingHoldAmount(reference);

        if (outstanding <= 0m)
            throw new DomainException($"No active hold exists for reference '{reference}'.");

        if (outstanding != amount.Amount)
            throw new DomainException(FormattableString.Invariant(
                $"Amount {amount.Amount:0.00} must equal the held amount {outstanding:0.00} for reference '{reference}'."));
    }

    private void EnsureCanAppend(LedgerEntryType type, Money amount, string reference)
    {
        if (string.IsNullOrWhiteSpace(reference))
            throw new DomainException("A ledger reference is required.");

        if (amount.Amount <= 0m)
            throw new DomainException("Amount must be greater than zero.");

        if (_entries.Any(e => e.Type == type && e.Reference == reference))
            throw new ConflictException($"A {type} entry with reference '{reference}' already exists on wallet {Id}.");
    }

    private LedgerEntry Append(LedgerEntryType type, Money amount, string reference, DateTime utcNow)
    {
        EnsureCanAppend(type, amount, reference);

        var entry = LedgerEntry.Create(Id, type, amount, reference, utcNow);
        _entries.Add(entry);
        Version++;
        return entry;
    }
}
