using PayLink.FeesCommissions.Domain.Entities;
using PayLink.FeesCommissions.Domain.Enums;
using PayLink.FeesCommissions.Domain.ValueObjects;
using PayLink.Shared.Exceptions;
using Xunit;
using static PayLink.UnitTests.FeesCommissions.TestData;

namespace PayLink.UnitTests.FeesCommissions;

public class FeeRuleTests
{
    private static FeeRule Create(FeeRuleParameters p) => FeeRule.Create(BillerId, null, p, Now);

    [Fact]
    public void Fixed_rule_requires_an_amount()
        => Assert.ThrowsAny<DomainException>(() => Create(new FeeRuleParameters(FeeType.Fixed)));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(100.01)]
    public void Percentage_must_be_in_the_range_above_0_up_to_100(double percentage)
        => Assert.ThrowsAny<DomainException>(
            () => Create(new FeeRuleParameters(FeeType.Percentage, Percentage: (decimal)percentage)));

    [Fact]
    public void Percentage_rule_requires_a_percentage()
        => Assert.ThrowsAny<DomainException>(() => Create(new FeeRuleParameters(FeeType.Percentage)));

    [Fact]
    public void Tiered_rule_requires_threshold_and_both_fees()
    {
        Assert.ThrowsAny<DomainException>(() => Create(new FeeRuleParameters(FeeType.Tiered, TierThreshold: M(200m))));
        Assert.ThrowsAny<DomainException>(() => Create(new FeeRuleParameters(
            FeeType.Tiered, TierThreshold: M(200m), TierBelowFee: M(2m))));
    }

    [Fact]
    public void Promotional_rule_needs_a_base_type_and_a_valid_window()
    {
        Assert.ThrowsAny<DomainException>(() => Create(new FeeRuleParameters(
            FeeType.Promotional, PromotionStart: Now, PromotionEnd: Now.AddDays(1))));

        Assert.ThrowsAny<DomainException>(() => Create(new FeeRuleParameters(
            FeeType.Promotional, FeeType.Promotional, PromotionStart: Now, PromotionEnd: Now.AddDays(1))));

        Assert.ThrowsAny<DomainException>(() => Create(new FeeRuleParameters(
            FeeType.Promotional, FeeType.Fixed, FixedAmount: M(2.50m), PromotionStart: Now, PromotionEnd: Now)));

        Assert.ThrowsAny<DomainException>(() => Create(new FeeRuleParameters(
            FeeType.Promotional, FeeType.Fixed, FixedAmount: M(2.50m))));
    }

    [Fact]
    public void Promotional_rule_still_validates_its_base_fee_fields()
        => Assert.ThrowsAny<DomainException>(() => Create(new FeeRuleParameters(
            FeeType.Promotional, FeeType.Fixed, PromotionStart: Now, PromotionEnd: Now.AddDays(1)))); // no FixedAmount

    [Fact]
    public void Base_type_is_only_valid_on_promotional_rules()
        => Assert.ThrowsAny<DomainException>(() => Create(new FeeRuleParameters(
            FeeType.Fixed, FeeType.Fixed, FixedAmount: M(2.50m))));

    [Fact]
    public void FR24_update_changes_the_values_and_revalidates()
    {
        var rule = ElectricityFixed();

        rule.Update(new FeeRuleParameters(FeeType.Fixed, FixedAmount: M(3m)), Now.AddHours(1));

        Assert.Equal(3m, rule.FixedAmount!.Amount);
        Assert.Equal(Now.AddHours(1), rule.UpdatedAt);
        Assert.ThrowsAny<DomainException>(() => rule.Update(new FeeRuleParameters(FeeType.Fixed), Now));
        Assert.Equal(3m, rule.FixedAmount!.Amount); // a failed update leaves the rule untouched
    }

    [Fact]
    public void Deactivate_and_activate_toggle_the_rule()
    {
        var rule = ElectricityFixed();
        Assert.True(rule.IsActive);

        rule.Deactivate(Now);
        Assert.False(rule.IsActive);

        rule.Activate(Now);
        Assert.True(rule.IsActive);
    }
}
