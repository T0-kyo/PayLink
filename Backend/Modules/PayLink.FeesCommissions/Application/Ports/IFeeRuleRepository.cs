using PayLink.FeesCommissions.Domain.Entities;

namespace PayLink.FeesCommissions.Application.Ports;

/// <summary>Repositories only modify the shared context – they NEVER call SaveChangesAsync (guardrail #4).</summary>
public interface IFeeRuleRepository
{
    Task<FeeRule?> GetByIdAsync(Guid feeRuleId, CancellationToken ct);

    /// <summary>The active rule for the service, falling back to the biller-wide rule (ServiceId == null).</summary>
    Task<FeeRule?> GetActiveRuleAsync(Guid billerId, Guid serviceId, CancellationToken ct);

    /// <summary>The active rule matching a biller code (biller-wide preferred).</summary>
    Task<FeeRule?> GetActiveRuleByBillerCodeAsync(string billerCode, CancellationToken ct);

    /// <summary>Is there another ACTIVE rule for exactly this (biller, service) scope? Used to keep one active rule per scope.</summary>
    Task<bool> ActiveRuleExistsAsync(Guid billerId, Guid? serviceId, Guid? excludingRuleId, CancellationToken ct);

    /// <summary>Is there another ACTIVE rule for this (billerCode, service) scope?</summary>
    Task<bool> ActiveRuleExistsByBillerCodeAsync(string billerCode, Guid? serviceId, Guid? excludingRuleId, CancellationToken ct);

    /// <summary>Decision #8: only one biller may run a 0-EGP promotion during any overlapping interval.</summary>
    Task<bool> OverlappingPromotionExistsAsync(DateTime start, DateTime end, Guid? excludingRuleId, CancellationToken ct);

    void Add(FeeRule rule);
}
