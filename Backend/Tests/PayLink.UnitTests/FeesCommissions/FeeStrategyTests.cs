using PayLink.FeesCommissions.Domain.Enums;
using PayLink.FeesCommissions.Domain.Factories;
using PayLink.FeesCommissions.Domain.Strategies;
using Xunit;
using static PayLink.UnitTests.FeesCommissions.TestData;

namespace PayLink.UnitTests.FeesCommissions;

/// <summary>FR-16: fee rules from section 2.6 of the brief.</summary>
public class FeeStrategyTests
{
    private readonly FeeStrategyFactory _factory = new();

    private decimal Fee(PayLink.FeesCommissions.Domain.Entities.FeeRule rule, decimal amount, DateTime? at = null)
        => _factory.Create(rule).Calculate(M(amount), rule, at ?? Now).Amount;

    [Theory]
    [InlineData(5)]
    [InlineData(350)]
    [InlineData(10000)]
    public void Electricity_and_water_pay_a_fixed_2_50(double amount)
        => Assert.Equal(2.50m, Fee(ElectricityFixed(), (decimal)amount));

    [Theory]
    [InlineData(200, 3.00)]   // 1.5 % of 200
    [InlineData(1000, 15.00)]
    [InlineData(40, 1.00)]    // 0.60 → minimum fee 1 EGP applies
    [InlineData(5, 1.00)]
    [InlineData(33.33, 1.00)] // 0.49995 → minimum
    [InlineData(100.50, 1.51)]// 1.5075 → rounds to 1.51
    public void Mobile_topup_is_1_5_percent_with_a_minimum_of_1_EGP(double amount, double expected)
        => Assert.Equal((decimal)expected, Fee(MobilePercentage(), (decimal)amount));

    [Theory]
    [InlineData(50, 2.00)]
    [InlineData(200, 2.00)]    // up to AND including the threshold
    [InlineData(200.01, 4.00)]
    [InlineData(5000, 4.00)]
    public void Internet_is_tiered_2_up_to_200_and_4_above(double amount, double expected)
        => Assert.Equal((decimal)expected, Fee(InternetTiered(), (decimal)amount));

    [Fact]
    public void Promotion_makes_the_fee_zero_inside_the_window_including_both_bounds()
    {
        var start = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = new DateTime(2026, 12, 31, 23, 59, 59, DateTimeKind.Utc);
        var rule = Promotion(FeeType.Fixed, start, end);

        Assert.Equal(0m, Fee(rule, 350m, start));
        Assert.Equal(0m, Fee(rule, 350m, new DateTime(2026, 12, 15, 0, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(0m, Fee(rule, 350m, end));
    }

    [Fact]
    public void Promotion_delegates_to_the_base_strategy_outside_the_window()
    {
        var start = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = new DateTime(2026, 12, 31, 23, 59, 59, DateTimeKind.Utc);

        Assert.Equal(2.50m, Fee(Promotion(FeeType.Fixed, start, end), 350m, start.AddSeconds(-1)));
        Assert.Equal(2.50m, Fee(Promotion(FeeType.Fixed, start, end), 350m, end.AddSeconds(1)));
        Assert.Equal(3.00m, Fee(Promotion(FeeType.Percentage, start, end), 200m, end.AddDays(1)));
        Assert.Equal(4.00m, Fee(Promotion(FeeType.Tiered, start, end), 500m, start.AddDays(-1)));
    }

    [Fact]
    public void Factory_builds_the_right_strategy_for_each_fee_type()
    {
        var start = Now.AddDays(-1);
        var end = Now.AddDays(1);

        Assert.IsType<FixedFeeStrategy>(_factory.Create(ElectricityFixed()));
        Assert.IsType<PercentageFeeStrategy>(_factory.Create(MobilePercentage()));
        Assert.IsType<TieredFeeStrategy>(_factory.Create(InternetTiered()));
        Assert.IsType<PromotionalFeeStrategy>(_factory.Create(Promotion(FeeType.Fixed, start, end)));
    }
}
