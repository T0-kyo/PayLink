using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PayLink.Contracts.Data;
using PayLink.FeesCommissions.Application.Ports;
using PayLink.FeesCommissions.Domain.Entities;
using PayLink.FeesCommissions.Domain.Enums;
using PayLink.FeesCommissions.Domain.ValueObjects;
using PayLink.Shared.ValueObjects;

namespace PayLink.FeesCommissions.Infrastructure.Seeding;

/// <summary>
/// Idempotently seeds the baseline fee rules from Student Brief section 2.6:
/// - Electricity (ELECTRO): Fixed 2.50 EGP
/// - Water (AQUA): Fixed 2.50 EGP
/// - Mobile top-up (TOPUP): 1.5% minimum 1.00 EGP
/// - Internet (NETCO): Tiered 2.00 EGP up to 200.00 EGP, 4.00 EGP above
/// </summary>
internal sealed class FeeRuleSeeder(
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ILogger<FeeRuleSeeder> logger) : IHostedService
{
    // Stable synthetic BillerIds until a Biller Catalog module owns the authoritative BILLERS rows.
    private static readonly Guid ElectroBillerId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid AquaBillerId = Guid.Parse("10000000-0000-0000-0000-000000000002");
    private static readonly Guid TopUpBillerId = Guid.Parse("10000000-0000-0000-0000-000000000003");
    private static readonly Guid NetCoBillerId = Guid.Parse("10000000-0000-0000-0000-000000000004");

    public async Task StartAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var rules = scope.ServiceProvider.GetRequiredService<IFeeRuleRepository>();
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var now = clock.GetUtcNow().UtcDateTime;

            var seeds = new (Guid BillerId, string BillerCode, FeeRuleParameters Parameters)[]
            {
                (
                    ElectroBillerId,
                    "ELECTRO",
                    new FeeRuleParameters(
                        FeeType.Fixed,
                        BaseFeeType: null,
                        FixedAmount: new Money(2.50m),
                        Percentage: null,
                        MinimumFee: null,
                        TierThreshold: null,
                        TierBelowFee: null,
                        TierAboveFee: null,
                        PromotionStart: null,
                        PromotionEnd: null)
                ),
                (
                    AquaBillerId,
                    "AQUA",
                    new FeeRuleParameters(
                        FeeType.Fixed,
                        BaseFeeType: null,
                        FixedAmount: new Money(2.50m),
                        Percentage: null,
                        MinimumFee: null,
                        TierThreshold: null,
                        TierBelowFee: null,
                        TierAboveFee: null,
                        PromotionStart: null,
                        PromotionEnd: null)
                ),
                (
                    TopUpBillerId,
                    "TOPUP",
                    new FeeRuleParameters(
                        FeeType.Percentage,
                        BaseFeeType: null,
                        FixedAmount: null,
                        Percentage: 1.5m,
                        MinimumFee: new Money(1.00m),
                        TierThreshold: null,
                        TierBelowFee: null,
                        TierAboveFee: null,
                        PromotionStart: null,
                        PromotionEnd: null)
                ),
                (
                    NetCoBillerId,
                    "NETCO",
                    new FeeRuleParameters(
                        FeeType.Tiered,
                        BaseFeeType: null,
                        FixedAmount: null,
                        Percentage: null,
                        MinimumFee: null,
                        TierThreshold: new Money(200.00m),
                        TierBelowFee: new Money(2.00m),
                        TierAboveFee: new Money(4.00m),
                        PromotionStart: null,
                        PromotionEnd: null)
                )
            };

            var added = 0;
            foreach (var (billerId, billerCode, parameters) in seeds)
            {
                if (await rules.ActiveRuleExistsByBillerCodeAsync(billerCode, null, null, ct))
                    continue;

                rules.Add(FeeRule.Create(billerId, null, parameters, now, billerCode));
                added++;
            }

            if (added > 0)
            {
                await db.SaveChangesAsync(ct);
                logger.LogInformation("Seeded {Count} default fee rule(s) from the brief.", added);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Default fee rules could not be seeded (is the database migrated?). Continuing without seeding.");
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
