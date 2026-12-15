using PayLink.Shared.Entities;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;

namespace PayLink.FeesCommissions.Domain.Entities;

/// <summary>What PayLink pays an agent for one completed payment (FR-17). One row per payment.</summary>
public sealed class Commission : BaseEntity
{
    private Commission()
    {
        // Required by EF Core.
        ServiceFee = default!;
        CommissionAmount = default!;
    }

    public Guid AgentId { get; private set; }
    public Guid PaymentId { get; private set; }
    public Money ServiceFee { get; private set; }
    public Money CommissionAmount { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public static Commission Record(
        Guid agentId, Guid paymentId, Money serviceFee, Money commissionAmount, DateTime utcNow)
    {
        if (commissionAmount.Amount > serviceFee.Amount)
            throw new DomainException("A commission cannot exceed the service fee it is calculated from.");

        return new Commission
        {
            Id = Guid.NewGuid(),
            AgentId = agentId,
            PaymentId = paymentId,
            ServiceFee = serviceFee,
            CommissionAmount = commissionAmount,
            CreatedAt = utcNow
        };
    }
}
