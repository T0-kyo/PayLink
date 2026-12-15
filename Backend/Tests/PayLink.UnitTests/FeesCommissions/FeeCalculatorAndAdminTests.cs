using PayLink.FeesCommissions.Application.Commands.CreateFeeRule;
using PayLink.FeesCommissions.Application.Commands.UpdateFeeRule;
using PayLink.FeesCommissions.Application.DTOs;
using PayLink.FeesCommissions.Application.Services;
using PayLink.FeesCommissions.Domain.Entities;
using PayLink.FeesCommissions.Domain.Enums;
using PayLink.FeesCommissions.Domain.Exceptions;
using PayLink.FeesCommissions.Domain.Factories;
using PayLink.FeesCommissions.Domain.ValueObjects;
using PayLink.Shared.Exceptions;
using PayLink.UnitTests.Support;
using Xunit;
using static PayLink.UnitTests.FeesCommissions.TestData;

namespace PayLink.UnitTests.FeesCommissions;

public class FeeCalculatorTests
{
    private readonly FakeFeeRuleRepository _rules = new();
    private readonly FeeCalculator _calculator;

    public FeeCalculatorTests() => _calculator = new FeeCalculator(_rules, new FeeStrategyFactory());

    [Fact]
    public async Task Brief_example_350_EGP_electricity_bill_gets_a_2_50_fee()
    {
        _rules.Items.Add(ElectricityFixed());

        var fee = await _calculator.CalculateAsync(BillerId, ServiceId, M(350m), Now);

        Assert.Equal(2.50m, fee.Amount);
    }

    [Fact]
    public async Task Missing_rule_is_a_FeeRuleNotFoundException()
        => await Assert.ThrowsAnyAsync<FeeRuleNotFoundException>(
            () => _calculator.CalculateAsync(BillerId, ServiceId, M(100m), Now));

    [Fact]
    public async Task Inactive_rules_are_ignored()
    {
        var rule = ElectricityFixed();
        rule.Deactivate(Now);
        _rules.Items.Add(rule);

        await Assert.ThrowsAnyAsync<FeeRuleNotFoundException>(
            () => _calculator.CalculateAsync(BillerId, ServiceId, M(100m), Now));
    }

    [Fact]
    public async Task Service_specific_rule_beats_the_biller_wide_rule()
    {
        _rules.Items.Add(ElectricityFixed()); // biller-wide: 2.50
        _rules.Items.Add(FeeRule.Create(BillerId, ServiceId,
            new FeeRuleParameters(FeeType.Fixed, FixedAmount: M(9m)), Now));

        var fee = await _calculator.CalculateAsync(BillerId, ServiceId, M(100m), Now);

        Assert.Equal(9m, fee.Amount);
    }

    [Fact]
    public async Task Promotion_gives_a_zero_fee_during_the_window_only()
    {
        _rules.Items.Add(Promotion(FeeType.Fixed, Now.AddDays(-1), Now.AddDays(1)));

        Assert.Equal(0m, (await _calculator.CalculateAsync(BillerId, ServiceId, M(100m), Now)).Amount);
        Assert.Equal(2.50m, (await _calculator.CalculateAsync(BillerId, ServiceId, M(100m), Now.AddDays(2))).Amount);
    }
}

public class FeeRuleAdminHandlerTests
{
    private readonly FakeFeeRuleRepository _rules = new();
    private readonly FakeDbContext _db = new();
    private readonly FixedTimeProvider _clock = new(new DateTimeOffset(Now));

    private static FeeRuleInputDto Fixed(decimal amount)
        => new(FeeType.Fixed, null, amount, null, null, null, null, null, null, null);

    [Fact]
    public async Task Create_adds_an_active_rule_and_saves_once()
    {
        var handler = new CreateFeeRuleHandler(_rules, _db, _clock);

        var id = await handler.Handle(new CreateFeeRuleCommand(BillerId, null, Fixed(2.50m)), default);

        Assert.Equal(id, _rules.Items.Single().Id);
        Assert.True(_rules.Items.Single().IsActive);
        Assert.Equal(1, _db.SaveCount);
    }

    [Fact]
    public async Task Create_refuses_a_second_active_rule_for_the_same_scope()
    {
        var handler = new CreateFeeRuleHandler(_rules, _db, _clock);
        await handler.Handle(new CreateFeeRuleCommand(BillerId, null, Fixed(2.50m)), default);

        await Assert.ThrowsAnyAsync<ConflictException>(
            () => handler.Handle(new CreateFeeRuleCommand(BillerId, null, Fixed(3m)), default));
    }

    [Fact]
    public async Task Create_with_invalid_parameters_throws_and_saves_nothing()
    {
        var handler = new CreateFeeRuleHandler(_rules, _db, _clock);
        var invalid = new FeeRuleInputDto(FeeType.Percentage, null, null, 150m, null, null, null, null, null, null);

        await Assert.ThrowsAnyAsync<DomainException>(
            () => handler.Handle(new CreateFeeRuleCommand(BillerId, null, invalid), default));

        Assert.Equal(0, _rules.Items.Count);
        Assert.Equal(0, _db.SaveCount);
    }

    [Fact]
    public async Task FR24_update_changes_the_fee_without_a_redeploy()
    {
        var rule = ElectricityFixed();
        _rules.Items.Add(rule);
        var handler = new UpdateFeeRuleHandler(_rules, _db, _clock);

        await handler.Handle(new UpdateFeeRuleCommand(rule.Id, Fixed(3m), true), default);

        Assert.Equal(3m, rule.FixedAmount!.Amount);
        Assert.Equal(1, _db.SaveCount);
    }

    [Fact]
    public async Task Update_of_an_unknown_rule_is_not_found()
    {
        var handler = new UpdateFeeRuleHandler(_rules, _db, _clock);

        await Assert.ThrowsAnyAsync<FeeRuleNotFoundException>(
            () => handler.Handle(new UpdateFeeRuleCommand(Guid.NewGuid(), Fixed(3m), true), default));
    }

    [Fact]
    public async Task Reactivating_a_rule_is_refused_when_another_active_rule_exists_for_the_scope()
    {
        var old = ElectricityFixed();
        old.Deactivate(Now);
        _rules.Items.Add(old);
        _rules.Items.Add(ElectricityFixed()); // the currently active rule for the same scope
        var handler = new UpdateFeeRuleHandler(_rules, _db, _clock);

        await Assert.ThrowsAnyAsync<ConflictException>(
            () => handler.Handle(new UpdateFeeRuleCommand(old.Id, Fixed(2.50m), true), default));
    }
}
