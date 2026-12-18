using Microsoft.Extensions.Logging.Abstractions;
using PayLink.Contracts.Fees;
using PayLink.Contracts.Payments;
using PayLink.Contracts.Security;
using PayLink.Shared.Exceptions;
using PayLink.Contracts.Wallet;
using PayLink.FeesCommissions.Application.Commands.RecordCommission;
using PayLink.FeesCommissions.Application.EventHandlers;
using PayLink.FeesCommissions.Application.Queries.GetCommissions;
using PayLink.FeesCommissions.Application.Services;
using PayLink.FeesCommissions.Domain.Entities;
using PayLink.UnitTests.Support;
using Xunit;
using static PayLink.UnitTests.FeesCommissions.TestData;

namespace PayLink.UnitTests.FeesCommissions;

public class CommissionCalculatorTests
{
    private readonly CommissionCalculator _calculator = new(Settings());

    [Theory]
    [InlineData(2.50, 1.00)]  // brief: 40 % of the 2.50 EGP electricity fee
    [InlineData(4.00, 1.60)]
    [InlineData(1.00, 0.40)]
    [InlineData(0.33, 0.13)]  // 0.132 → rounded to 2 decimals
    [InlineData(0.00, 0.00)]  // promotional payment earns nothing
    public void Commission_is_40_percent_of_the_service_fee(double fee, double expected)
        => Assert.Equal((decimal)expected, _calculator.Calculate(M((decimal)fee)).Amount);
}

public class RecordCommissionHandlerTests
{
    private readonly FakeCommissionRepository _commissions = new();
    private readonly FakeWalletService _wallets = new();
    private readonly FakeOutbox _outbox = new();
    private readonly FakeDbContext _db = new();
    private readonly RecordCommissionHandler _handler;

    public RecordCommissionHandlerTests()
        => _handler = new RecordCommissionHandler(
            _commissions, new CommissionCalculator(Settings()), _wallets, _outbox, _db,
            new FixedTimeProvider(new DateTimeOffset(Now)), NullLogger<RecordCommissionHandler>.Instance);

    [Fact]
    public async Task Records_the_commission_credits_the_agent_wallet_and_saves_exactly_once()
    {
        var paymentId = Guid.NewGuid();
        var agentId = Guid.NewGuid();
        var agentWalletId = Guid.NewGuid();

        await _handler.Handle(new RecordCommissionCommand(paymentId, agentId, agentWalletId, M(2.50m)), default);

        var commission = _commissions.Items.Single();
        Assert.Equal(paymentId, commission.PaymentId);
        Assert.Equal(agentId, commission.AgentId);
        Assert.Equal(2.50m, commission.ServiceFee.Amount);
        Assert.Equal(1.00m, commission.CommissionAmount.Amount);

        var credit = _wallets.Credits.Single();
        Assert.Equal(agentWalletId, credit.WalletId);
        Assert.Equal(1.00m, credit.Amount.Amount);
        Assert.Equal(CreditType.Commission, credit.Type);
        Assert.Equal($"commission:{paymentId}", credit.Reference);

        Assert.Equal(1, _db.SaveCount);
    }

    [Fact]
    public async Task OUTBOX_enqueues_CommissionRecordedEvent_in_the_same_unit_of_work()
    {
        var paymentId = Guid.NewGuid();
        var agentId = Guid.NewGuid();
        var agentWalletId = Guid.NewGuid();

        await _handler.Handle(new RecordCommissionCommand(paymentId, agentId, agentWalletId, M(2.50m)), default);

        var evt = _outbox.Of<CommissionRecordedEvent>().Single();
        Assert.Equal(paymentId, evt.PaymentId);
        Assert.Equal(agentId, evt.AgentId);
        Assert.Equal(agentWalletId, evt.AgentWalletId);
        Assert.Equal(1.00m, evt.CommissionAmount.Amount);
        Assert.Equal(1, _db.SaveCount); // one save commits commission row + credit + outbox message
    }

    [Fact]
    public async Task Duplicate_event_delivery_is_ignored_so_the_agent_is_paid_once()
    {
        var command = new RecordCommissionCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), M(2.50m));

        await _handler.Handle(command, default);
        await _handler.Handle(command, default);

        Assert.Single(_commissions.Items);
        Assert.Single(_wallets.Credits);
        Assert.Single(_outbox.Events); // no second announcement either
        Assert.Equal(1, _db.SaveCount);
    }

    [Fact]
    public async Task Zero_fee_promotional_payment_keeps_a_zero_commission_record_but_writes_no_ledger_entry()
    {
        await _handler.Handle(new RecordCommissionCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), M(0m)), default);

        Assert.Equal(0m, _commissions.Items.Single().CommissionAmount.Amount);
        Assert.Empty(_wallets.Credits);
        Assert.Empty(_outbox.Events); // nothing was credited, so nothing to announce
    }

    [Fact]
    public async Task Idempotency_key_is_derived_from_the_payment()
    {
        var paymentId = Guid.NewGuid();
        var command = new RecordCommissionCommand(paymentId, Guid.NewGuid(), Guid.NewGuid(), M(2.50m));

        Assert.Equal($"commission:{paymentId}", command.IdempotencyKey);
        await Task.CompletedTask;
    }
}

public class PaymentCompletedEventHandlerTests
{
    [Fact]
    public async Task Payment_made_at_an_agent_terminal_triggers_RecordCommission()
    {
        var (sender, spy) = SenderSpy.Create();
        var lookup = new FakeAccountLookupService();
        var paymentId = Guid.NewGuid();
        var agentId = Guid.NewGuid();
        var agentWalletId = Guid.NewGuid();
        lookup.Accounts[agentId] = new PayLink.Contracts.Accounts.AccountWalletSummary(agentId, agentWalletId, PayLinkRoles.Agent, false);
        var handler = new PaymentCompletedEventHandler(lookup, sender);

        await handler.Handle(
            new PaymentCompletedEvent(paymentId, agentId, "ELECTRO", 350m, 2.50m, Now), default);

        var sent = Assert.IsType<RecordCommissionCommand>(spy.Sent.Single());
        Assert.Equal(paymentId, sent.PaymentId);
        Assert.Equal(agentId, sent.AgentId);
        Assert.Equal(agentWalletId, sent.AgentWalletId);
        Assert.Equal(2.50m, sent.ServiceFee.Amount);
    }

    [Fact]
    public async Task Payment_without_an_agent_earns_no_commission()
    {
        var (sender, spy) = SenderSpy.Create();
        var lookup = new FakeAccountLookupService();
        var customerId = Guid.NewGuid();
        lookup.Accounts[customerId] = new PayLink.Contracts.Accounts.AccountWalletSummary(customerId, Guid.NewGuid(), PayLinkRoles.Customer, false);
        var handler = new PaymentCompletedEventHandler(lookup, sender);

        await handler.Handle(new PaymentCompletedEvent(Guid.NewGuid(), customerId, "ELECTRO", 350m, 2.50m, Now), default);

        Assert.Empty(spy.Sent);
    }

    [Fact]
    public async Task Unknown_account_earns_no_commission()
    {
        var (sender, spy) = SenderSpy.Create();
        var handler = new PaymentCompletedEventHandler(new FakeAccountLookupService(), sender);

        await handler.Handle(new PaymentCompletedEvent(Guid.NewGuid(), Guid.NewGuid(), "ELECTRO", 350m, 2.50m, Now), default);

        Assert.Empty(spy.Sent);
    }
}

/// <summary>AUTHORIZATION: who may read which commissions.</summary>
public class CommissionAccessPolicyTests
{
    private static CommissionAccessPolicy For(FakeCurrentUser user) => new(user);

    [Fact]
    public void Agent_is_always_restricted_to_their_own_commissions()
    {
        var agentId = Guid.NewGuid();
        var policy = For(FakeCurrentUser.As(PayLinkRoles.Agent, agentId));

        Assert.Equal(agentId, policy.ResolveAgentFilter(null));
        Assert.Equal(agentId, policy.ResolveAgentFilter(agentId));
    }

    [Fact]
    public void Agent_asking_for_another_agents_commissions_gets_403()
        => Assert.ThrowsAny<ForbiddenException>(
            () => For(FakeCurrentUser.As(PayLinkRoles.Agent)).ResolveAgentFilter(Guid.NewGuid()));

    [Theory]
    [InlineData("Support")]
    [InlineData("Admin")]
    public void Staff_can_see_everything_or_filter_by_agent(string role)
    {
        var policy = For(FakeCurrentUser.As(role));
        var someAgent = Guid.NewGuid();

        Assert.Null(policy.ResolveAgentFilter(null));
        Assert.Equal(someAgent, policy.ResolveAgentFilter(someAgent));
    }

    [Fact]
    public void Customers_cannot_view_commissions()
        => Assert.ThrowsAny<ForbiddenException>(() => For(FakeCurrentUser.As(PayLinkRoles.Customer)).ResolveAgentFilter(null));

    [Fact]
    public void Anonymous_gets_401()
        => Assert.ThrowsAny<UnauthorizedException>(() => For(FakeCurrentUser.Anonymous()).ResolveAgentFilter(null));
}

public class GetCommissionsHandlerTests
{
    [Fact]
    public async Task Agent_sees_only_own_commissions_and_staff_can_filter_by_agent_and_dates()
    {
        var agent1 = Guid.NewGuid();
        var agent2 = Guid.NewGuid();
        var c1 = Commission.Record(agent1, Guid.NewGuid(), M(2.50m), M(1.00m), Now);
        var c2 = Commission.Record(agent2, Guid.NewGuid(), M(4.00m), M(1.60m), Now.AddHours(1));
        var c3 = Commission.Record(agent1, Guid.NewGuid(), M(5.00m), M(2.00m), Now.AddHours(2));

        var db = new FakeDbContext().RegisterSet(new List<Commission> { c1, c2, c3 });

        var agentHandler = new GetCommissionsHandler(
            db, Settings(), new CommissionAccessPolicy(FakeCurrentUser.As(PayLinkRoles.Agent, agent1)));
        var agentPage = await agentHandler.Handle(new GetCommissionsQuery(null, null, null, 1, 10), default);
        Assert.Equal(2, agentPage.TotalCount);
        Assert.All(agentPage.Items, item => Assert.Equal(agent1, item.AgentId));
        Assert.Equal(c3.Id, agentPage.Items[0].Id); // newest first

        var staffHandler = new GetCommissionsHandler(
            db, Settings(), new CommissionAccessPolicy(FakeCurrentUser.As(PayLinkRoles.Admin)));
        var filtered = await staffHandler.Handle(
            new GetCommissionsQuery(agent2, Now.AddMinutes(30), Now.AddHours(2), 1, 10), default);
        Assert.Single(filtered.Items);
        Assert.Equal(c2.Id, filtered.Items[0].Id);

        await Assert.ThrowsAsync<DomainException>(() => staffHandler.Handle(
            new GetCommissionsQuery(null, Now.AddHours(2), Now, 1, 10), default));
    }
}
