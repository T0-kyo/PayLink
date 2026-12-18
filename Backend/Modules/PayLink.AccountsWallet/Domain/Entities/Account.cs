using PayLink.AccountsWallet.Domain.Enums;
using PayLink.AccountsWallet.Domain.Exceptions;
using PayLink.Shared.Entities;
using PayLink.Shared.Exceptions;

namespace PayLink.AccountsWallet.Domain.Entities;

/// <summary>
/// Aggregate root: identity, verification level and blocked flag (FR-1, FR-2, FR-21).
/// The account owns NO money – money lives in the <see cref="Wallet"/> ledger.
/// </summary>
public sealed class Account : BaseEntity
{
    private Account()
    {
        // Required by EF Core.
        Phone = string.Empty;
        Name = string.Empty;
        PasswordHash = string.Empty;
    }

    public string Phone { get; private set; }
    public string Name { get; private set; }
    /// <summary>Salted PBKDF2 hash. The plain password is never stored, logged or returned.</summary>
    public string PasswordHash { get; private set; }
    public AccountType Type { get; private set; }
    public VerificationLevel VerificationLevel { get; private set; }
    public DateTime? VerifiedAt { get; private set; }
    public bool IsBlocked { get; private set; }
    public string? BlockReason { get; private set; }
    public DateTime? BlockedAt { get; private set; }

    /// <summary>FR-1: every new account starts with the Basic verification level.</summary>
    public static Account Register(string phone, string name, AccountType type, string passwordHash, DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(phone))
            throw new DomainException("Phone number is required.");
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Name is required.");
        if (string.IsNullOrWhiteSpace(passwordHash))
            throw new DomainException("A password hash is required.");
        if (!Enum.IsDefined(type))
            throw new DomainException("Invalid account type.");

        return new Account
        {
            Phone = phone.Trim(),
            Name = name.Trim(),
            PasswordHash = passwordHash,
            Type = type,
            VerificationLevel = VerificationLevel.Basic,
            IsBlocked = false,
            CreatedAt = utcNow
        };
    }

    /// <summary>FR-2: raises the limits. Idempotent – upgrading a verified account is a no-op.</summary>
    public void UpgradeToVerified(DateTime? utcNow = null)
    {
        if (VerificationLevel == VerificationLevel.Verified)
            return;

        var now = utcNow ?? DateTime.UtcNow;
        VerificationLevel = VerificationLevel.Verified;
        VerifiedAt = now;
        UpdatedAt = now;
    }

    /// <summary>FR-21: support can block an account.</summary>
    public void Block(string reason, DateTime? utcNow = null)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("A reason is required to block an account.");
        EnsureNotBlocked();

        var now = utcNow ?? DateTime.UtcNow;
        IsBlocked = true;
        BlockReason = reason.Trim();
        BlockedAt = now;
        UpdatedAt = now;
    }

    /// <summary>FR-21: support can unblock an account. Idempotent.</summary>
    public void Unblock(DateTime? utcNow = null)
    {
        if (!IsBlocked)
            return;

        IsBlocked = false;
        BlockReason = null;
        BlockedAt = null;
        UpdatedAt = utcNow ?? DateTime.UtcNow;
    }

    public void EnsureNotBlocked()
    {
        if (IsBlocked)
            throw new AccountBlockedException(Id);
    }
}
