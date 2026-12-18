using PayLink.Contracts.Fees;
using PayLink.FeesCommissions.Application.Commands.CreateFeeRule;
using PayLink.FeesCommissions.Application.Commands.UpdateFeeRule;
using PayLink.FeesCommissions.Application.DTOs;
using PayLink.FeesCommissions.Application.Queries.CalculateFee;
using PayLink.FeesCommissions.Application.Queries.GetFeeRules;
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

    public FeeCalculatorTests() => _calculator = new FeeCalculator(
        _rules, new FeeStrategyFactory(), new FixedTimeProvider(new DateTimeOffset(Now)));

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

    [Fact]
    public async Task IFeeCalculator_CalculateFeeAsync_resolves_by_biller_code_case_insensitively()
    {
        _rules.Items.Add(ElectricityFixed());
        _rules.Items.Add(MobilePercentage());

        IFeeCalculator contract = _calculator;
        Assert.Equal(2.50m, await contract.CalculateFeeAsync("electro", 350m, Guid.NewGuid()));
        Assert.Equal(3.00m, await contract.CalculateFeeAsync("TOPUP", 200m, Guid.NewGuid()));
        await Assert.ThrowsAsync<FeeRuleNotFoundException>(() => contract.CalculateFeeAsync("UNKNOWN", 100m, Guid.NewGuid()));
        await Assert.ThrowsAsync<DomainException>(() => contract.CalculateFeeAsync(" ", 100m, Guid.NewGuid()));
    }
}

public class FeeRuleAdminHandlerTests
{
    private readonly FakeFeeRuleRepository _rules = new();
    private readonly FakeOutbox _outbox = new();
    private readonly FakeDbContext _db = new();
    private readonly FixedTimeProvider _clock = new(new DateTimeOffset(Now));

    private static FeeRuleInputDto Fixed(decimal amount)
        => new(FeeType.Fixed, null, amount, null, null, null, null, null, null, null);

    private static FeeRuleInputDto Promo(DateTime start, DateTime end)
        => new(FeeType.Promotional, FeeType.Fixed, 2.50m, null, null, null, null, null, start, end);

    [Fact]
    public async Task Create_adds_an_active_rule_and_saves_once()
    {
        var handler = new CreateFeeRuleHandler(_rules, _outbox, _db, _clock);

        var id = await handler.Handle(new CreateFeeRuleCommand(BillerId, null, Fixed(2.50m), "ELECTRO"), default);

        Assert.Equal(id, _rules.Items.Single().Id);
        Assert.True(_rules.Items.Single().IsActive);
        Assert.Equal("ELECTRO", _rules.Items.Single().BillerCode);
        Assert.Single(_outbox.Of<FeeRuleCreatedEvent>());
        Assert.Equal(1, _db.SaveCount);
    }

    [Fact]
    public async Task Create_refuses_a_second_active_rule_for_the_same_scope()
    {
        var handler = new CreateFeeRuleHandler(_rules, _outbox, _db, _clock);
        await handler.Handle(new CreateFeeRuleCommand(BillerId, null, Fixed(2.50m)), default);

        await Assert.ThrowsAnyAsync<ConflictException>(
            () => handler.Handle(new CreateFeeRuleCommand(BillerId, null, Fixed(3m)), default));
    }

    [Fact]
    public async Task Create_with_invalid_parameters_throws_and_saves_nothing()
    {
        var handler = new CreateFeeRuleHandler(_rules, _outbox, _db, _clock);
        var invalid = new FeeRuleInputDto(FeeType.Percentage, null, null, 150m, null, null, null, null, null, null);

        await Assert.ThrowsAnyAsync<DomainException>(
            () => handler.Handle(new CreateFeeRuleCommand(BillerId, null, invalid), default));

        Assert.Empty(_rules.Items);
        Assert.Equal(0, _db.SaveCount);
    }

    [Fact]
    public async Task FR24_update_changes_the_fee_without_a_redeploy()
    {
        var rule = ElectricityFixed();
        _rules.Items.Add(rule);
        var handler = new UpdateFeeRuleHandler(_rules, _outbox, _db, _clock);

        await handler.Handle(new UpdateFeeRuleCommand(rule.Id, Fixed(3m), true), default);

        Assert.Equal(3m, rule.FixedAmount!.Amount);
        Assert.Single(_outbox.Of<FeeRuleUpdatedEvent>());
        Assert.Equal(1, _db.SaveCount);
    }

    [Fact]
    public async Task Update_of_an_unknown_rule_is_not_found()
    {
        var handler = new UpdateFeeRuleHandler(_rules, _outbox, _db, _clock);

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
        var handler = new UpdateFeeRuleHandler(_rules, _outbox, _db, _clock);

        await Assert.ThrowsAnyAsync<ConflictException>(
            () => handler.Handle(new UpdateFeeRuleCommand(old.Id, Fixed(2.50m), true), default));
    }

    [Fact]
    public async Task Decision8_Create_and_Update_reject_overlapping_promotions_across_billers()
    {
        var create = new CreateFeeRuleHandler(_rules, _outbox, _db, _clock);
        var update = new UpdateFeeRuleHandler(_rules, _outbox, _db, _clock);

        var dec1 = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var dec10 = new DateTime(2026, 12, 10, 23, 59, 59, DateTimeKind.Utc);
        var billerA = Guid.NewGuid();
        var billerB = Guid.NewGuid();

        await create.Handle(new CreateFeeRuleCommand(billerA, null, Promo(dec1, dec10), "ELECTRO"), default);

        // Overlapping window on another biller is rejected
        await Assert.ThrowsAsync<ConflictException>(() => create.Handle(
            new CreateFeeRuleCommand(billerB, null, Promo(dec1.AddDays(5), dec10.AddDays(5)), "AQUA"), default));

        // Non-overlapping window on billerB succeeds
        var billerBRuleId = await create.Handle(
            new CreateFeeRuleCommand(billerB, null, Promo(dec10.AddSeconds(1), dec10.AddDays(5)), "AQUA"), default);

        // Updating billerB to overlap billerA is rejected
        await Assert.ThrowsAsync<ConflictException>(() => update.Handle(
            new UpdateFeeRuleCommand(billerBRuleId, Promo(dec10, dec10.AddDays(5)), true), default));

        // Deactivating billerB is always allowed even if dates overlap
        await update.Handle(
            new UpdateFeeRuleCommand(billerBRuleId, Promo(dec1, dec10), false), default);
        Assert.False(_rules.Items.Single(r => r.Id == billerBRuleId).IsActive);
    }

    [Fact]
    public async Task Update_without_biller_code_preserves_existing_biller_code()
    {
        var rule = ElectricityFixed();
        _rules.Items.Add(rule);
        var handler = new UpdateFeeRuleHandler(_rules, _outbox, _db, _clock);

        await handler.Handle(new UpdateFeeRuleCommand(rule.Id, Fixed(3.50m), true), default);

        Assert.Equal("ELECTRO", rule.BillerCode);
    }
}

public class FeeQueryHandlerTests
{
    [Fact]
    public async Task GetFeeRules_filters_by_biller_and_active_status()
    {
        var active = ElectricityFixed();
        var inactive = MobilePercentage();
        inactive.Deactivate(Now);

        var db = new FakeDbContext().RegisterSet(new List<FeeRule> { active, inactive });
        var handler = new GetFeeRulesHandler(db);

        var activeOnly = await handler.Handle(new GetFeeRulesQuery(null, false), default);
        Assert.Single(activeOnly);
        Assert.Equal("ELECTRO", activeOnly[0].BillerCode);

        var all = await handler.Handle(new GetFeeRulesQuery(BillerId, true), default);
        Assert.Equal(2, all.Count);
    }

    [Fact]
    public async Task FR8_CalculateFee_returns_bill_fee_and_total_by_code_or_ids()
    {
        var rules = new FakeFeeRuleRepository();
        rules.Items.Add(ElectricityFixed());
        var calculator = new FeeCalculator(rules, new FeeStrategyFactory(), new FixedTimeProvider(new DateTimeOffset(Now)));
        var handler = new CalculateFeeHandler(calculator, FakeCurrentUser.As("Customer"), new FixedTimeProvider(new DateTimeOffset(Now)));

        var byCode = await handler.Handle(new CalculateFeeQuery("ELECTRO", null, null, 350m), default);
        Assert.Equal(350m, byCode.BillAmount);
        Assert.Equal(2.50m, byCode.ServiceFee);
        Assert.Equal(352.50m, byCode.TotalAmount);

        var byId = await handler.Handle(new CalculateFeeQuery(null, BillerId, ServiceId, 350m), default);
        Assert.Equal(352.50m, byId.TotalAmount);

        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(new CalculateFeeQuery(null, null, null, 100m), default));
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(new CalculateFeeQuery("ELECTRO", null, null, 0m), default));
    }
}
