using PayLink.AccountsWallet.Domain.Enums;
using PayLink.Shared.Entities;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;

namespace PayLink.AccountsWallet.Domain.Entities;

/// <summary>A request to add money to a wallet (FR-4). Pending → Completed | Failed (both final).</summary>
public sealed class TopUp : BaseEntity
{
    private TopUp()
    {
        // Required by EF Core.
        Amount = default!;
    }

    public Guid WalletId { get; private set; }
    public Money Amount { get; private set; }
    public TopUpMethod Method { get; private set; }
    public TopUpStatus Status { get; private set; }
    /// <summary>Set only for <see cref="TopUpMethod.AgentCash"/>: the agent who took the cash.</summary>
    public Guid? AgentId { get; private set; }
    public string? FailureReason { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? CompletedAt { get; private set; }

    /// <summary>Reference written on the ledger entry that credits this top-up.</summary>
    public string LedgerReference => $"topup:{Id}";

    public static TopUp Create(Guid walletId, Money amount, TopUpMethod method, Guid? agentId, DateTime utcNow)
    {
        if (amount.Amount <= 0m)
            throw new DomainException("Top-up amount must be greater than zero.");

        return new TopUp
        {
            Id = Guid.NewGuid(),
            WalletId = walletId,
            Amount = amount,
            Method = method,
            AgentId = agentId,
            Status = TopUpStatus.Pending,
            CreatedAt = utcNow
        };
    }

    public void Complete(DateTime utcNow)
    {
        EnsurePending();
        Status = TopUpStatus.Completed;
        CompletedAt = utcNow;
    }

    public void Fail(string reason, DateTime utcNow)
    {
        EnsurePending();
        Status = TopUpStatus.Failed;
        FailureReason = reason;
        CompletedAt = utcNow;
    }

    private void EnsurePending()
    {
        if (Status != TopUpStatus.Pending)
            throw new DomainException($"Top-up {Id} is already {Status} and cannot change.");
    }
}
