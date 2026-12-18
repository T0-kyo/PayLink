using Microsoft.Extensions.Options;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Wallet;
using PayLink.FeesCommissions.Application.Ports;
using PayLink.FeesCommissions.Application.Settings;
using PayLink.FeesCommissions.Domain.Entities;
using PayLink.FeesCommissions.Domain.Enums;
using PayLink.FeesCommissions.Domain.ValueObjects;
using PayLink.Shared.ValueObjects;

namespace PayLink.UnitTests.FeesCommissions;

internal static class TestData
{
    public static readonly DateTime Now = new(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);
    public static readonly Guid BillerId = Guid.NewGuid();
    public static readonly Guid ServiceId = Guid.NewGuid();

    public static Money M(decimal amount) => new(amount);

    public static IOptions<FeesCommissionsSettings> Settings() => Options.Create(new FeesCommissionsSettings
    {
        CommissionRate = 0.40m,
        DefaultPageSize = 20,
        MaxPageSize = 100
    });

    // The four rules from the business-rules table in the brief.
    public static FeeRule ElectricityFixed() =>
        FeeRule.Create(BillerId, null, new FeeRuleParameters(FeeType.Fixed, FixedAmount: M(2.50m)), Now, "ELECTRO");

    public static FeeRule MobilePercentage() =>
        FeeRule.Create(BillerId, null, new FeeRuleParameters(FeeType.Percentage, Percentage: 1.5m, MinimumFee: M(1m)), Now, "TOPUP");

    public static FeeRule InternetTiered() =>
        FeeRule.Create(BillerId, null, new FeeRuleParameters(
            FeeType.Tiered, TierThreshold: M(200m), TierBelowFee: M(2m), TierAboveFee: M(4m)), Now, "NETCO");

    public static FeeRule Promotion(FeeType baseType, DateTime start, DateTime end) =>
        FeeRule.Create(BillerId, null, new FeeRuleParameters(
            FeeType.Promotional, baseType,
            FixedAmount: M(2.50m), Percentage: 1.5m, MinimumFee: M(1m),
            TierThreshold: M(200m), TierBelowFee: M(2m), TierAboveFee: M(4m),
            PromotionStart: start, PromotionEnd: end), Now, "ELECTRO");
}

internal sealed class FakeFeeRuleRepository : IFeeRuleRepository
{
    public List<FeeRule> Items { get; } = new();

    public Task<FeeRule?> GetByIdAsync(Guid feeRuleId, CancellationToken ct)
        => Task.FromResult(Items.FirstOrDefault(r => r.Id == feeRuleId));

    public Task<FeeRule?> GetActiveRuleAsync(Guid billerId, Guid serviceId, CancellationToken ct)
        => Task.FromResult(Items
            .Where(r => r.IsActive && r.BillerId == billerId && (r.ServiceId == serviceId || r.ServiceId == null))
            .OrderBy(r => r.ServiceId == null ? 1 : 0)
            .FirstOrDefault());

    public Task<FeeRule?> GetActiveRuleByBillerCodeAsync(string billerCode, CancellationToken ct)
    {
        var normalized = billerCode.Trim().ToUpperInvariant();
        return Task.FromResult(Items
            .Where(r => r.IsActive && r.BillerCode == normalized)
            .OrderBy(r => r.ServiceId == null ? 0 : 1)
            .ThenBy(r => r.CreatedAt)
            .FirstOrDefault());
    }

    public Task<bool> ActiveRuleExistsAsync(Guid billerId, Guid? serviceId, Guid? excludingRuleId, CancellationToken ct)
        => Task.FromResult(Items.Any(r => r.IsActive && r.BillerId == billerId && r.ServiceId == serviceId
                                          && (excludingRuleId == null || r.Id != excludingRuleId)));

    public Task<bool> ActiveRuleExistsByBillerCodeAsync(string billerCode, Guid? serviceId, Guid? excludingRuleId, CancellationToken ct)
    {
        var normalized = billerCode.Trim().ToUpperInvariant();
        return Task.FromResult(Items.Any(r => r.IsActive && r.BillerCode == normalized && r.ServiceId == serviceId
                                          && (excludingRuleId == null || r.Id != excludingRuleId)));
    }

    public Task<bool> OverlappingPromotionExistsAsync(DateTime start, DateTime end, Guid? excludingRuleId, CancellationToken ct)
        => Task.FromResult(Items.Any(r => r.IsActive
                                          && r.FeeType == FeeType.Promotional
                                          && (excludingRuleId == null || r.Id != excludingRuleId)
                                          && r.PromotionStart <= end
                                          && r.PromotionEnd >= start));

    public void Add(FeeRule rule) => Items.Add(rule);
}

internal sealed class FakeCommissionRepository : ICommissionRepository
{
    public List<Commission> Items { get; } = new();

    public Task<bool> ExistsForPaymentAsync(Guid paymentId, CancellationToken ct)
        => Task.FromResult(Items.Any(c => c.PaymentId == paymentId));

    public void Add(Commission commission) => Items.Add(commission);
}

internal sealed class FakeWalletService : IWalletService, IWalletCreditService
{
    public List<(Guid WalletId, Money Amount, string Reference, CreditType Type)> Credits { get; } = new();

    public Task<bool> HoldFundsAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default)
        => throw new NotSupportedException();

    public Task CaptureHoldAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default)
        => throw new NotSupportedException();

    public Task ReleaseHoldAsync(Guid accountId, Guid paymentId, decimal amount, CancellationToken ct = default)
        => throw new NotSupportedException();

    public Task CreditAsync(Guid walletId, Money amount, string reference, CreditType type = CreditType.Standard, CancellationToken ct = default)
    {
        Credits.Add((walletId, amount, reference, type));
        return Task.CompletedTask;
    }
}

internal sealed class FakeAccountLookupService : IAccountLookupService
{
    public Dictionary<Guid, AccountWalletSummary> Accounts { get; } = new();

    public Task<AccountWalletSummary?> GetByIdAsync(Guid accountId, CancellationToken ct = default)
        => Task.FromResult(Accounts.TryGetValue(accountId, out var summary) ? summary : null);
}
