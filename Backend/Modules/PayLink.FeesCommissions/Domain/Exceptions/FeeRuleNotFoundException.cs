using PayLink.Shared.Exceptions;

namespace PayLink.FeesCommissions.Domain.Exceptions;

/// <summary>→ HTTP 404 (NotFoundException).</summary>
public sealed class FeeRuleNotFoundException : NotFoundException
{
    public FeeRuleNotFoundException(Guid feeRuleId)
        : base($"Fee rule {feeRuleId} was not found.")
    {
    }

    public FeeRuleNotFoundException(Guid billerId, Guid serviceId)
        : base($"No active fee rule exists for biller {billerId}, service {serviceId}.")
    {
    }

    public FeeRuleNotFoundException(string billerCode)
        : base($"No active fee rule exists for biller '{billerCode}'.")
    {
    }
}
