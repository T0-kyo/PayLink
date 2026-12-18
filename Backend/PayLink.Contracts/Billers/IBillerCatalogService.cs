using PayLink.Shared.ValueObjects;


namespace PayLink.Contracts.Billers;

public record RequiredFieldInfo(string Name, string Label);

public record BillerInfo(
    Guid Id,
    string Code,
    string Name,
    string ApiVersion,
    Money MinAmount,
    Money MaxAmount,
    IReadOnlyList<RequiredFieldInfo> RequiredFields,
    bool SupportsInquiry,
    bool SupportsReconciliation,
    bool Active);

public interface IBillerCatalogService
{
    Task<BillerInfo?> GetByCodeAsync(string billerCode, CancellationToken ct = default);

    Task<IReadOnlyList<BillerInfo>> GetActiveBillersAsync(CancellationToken ct = default);

    Task EnsurePaymentAllowedAsync(
        string billerCode,
        Money amount,
        string customerReference,
        CancellationToken ct = default);

    Task EnsureInquiryAllowedAsync(
        string billerCode,
        string customerReference,
        CancellationToken ct = default);
}