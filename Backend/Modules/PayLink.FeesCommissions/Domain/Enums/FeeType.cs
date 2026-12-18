namespace PayLink.FeesCommissions.Domain.Enums;

public enum FeeType
{
    Fixed = 0,
    Percentage = 1,
    Tiered = 2,
    /// <summary>Decorates another fee type: 0 during the promotion window, otherwise the base fee.</summary>
    Promotional = 3
}
