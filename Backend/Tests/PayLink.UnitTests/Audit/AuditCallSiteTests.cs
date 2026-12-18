using MediatR;
using Microsoft.EntityFrameworkCore;
using PayLink.Audit.Domain;
using PayLink.Audit.Infrastructure.Persistence.Configurations;
using PayLink.BillerCatalog.Application.Commands;
using PayLink.BillerCatalog.Domain;
using PayLink.BillerCatalog.Infrastructure.Persistence.Configurations;
using PayLink.Contracts.Audit;
using PayLink.Contracts.Data;
using PayLink.Contracts.Outbox;
using PayLink.PaymentProcessing.Application;
using PayLink.PaymentProcessing.Domain;
using PayLink.PaymentProcessing.Infrastructure.Persistence.Configurations;
using PayLink.Shared.ValueObjects;

namespace PayLink.Tests.Audit;

/// <summary>
/// FR-25 at the call sites: the admin and support actions the brief names must leave an audit entry
/// with who, when, what and why.
/// </summary>
public class AuditCallSiteTests
{
    // ---------- Admin: biller catalog ----------

    [Fact]
    public async Task CreatingABiller_IsAuditedWithTheAdminActorAndTheReason()
    {
        await using var db = NewDb();
        var audit = new FakeAuditLogger();
        var admin = Guid.NewGuid();

        var handler = new CreateBillerCommandHandler(db, new FakeOutboxWriter(), audit);

        await handler.Handle(new CreateBillerCommand(
            "TESTCO", "Test utility", new Money(5m), new Money(1000m), "[]", true, true,
            ActorReason: "New internet biller", ActorAccountId: admin), default);

        var record = Assert.Single(audit.Records);
        Assert.Equal(AuditActions.BillerCreated, record.Action);
        Assert.Equal(AuditEntityTypes.Biller, record.EntityType);
        Assert.Equal(admin, record.ActorAccountId);
        Assert.Equal(AuditActorKinds.Admin, record.ActorKind);
        Assert.Equal("New internet biller", record.Reason);
        Assert.Contains("TESTCO", record.Details);
    }

    [Fact]
    public async Task TheRealAuditLogger_PersistsTheEntryTogetherWithTheBiller()
    {
        await using var db = NewDb();
        var admin = Guid.NewGuid();

        // Real logger, so this proves the entry is saved by the handler's own SaveChangesAsync.
        var handler = new CreateBillerCommandHandler(db, new FakeOutboxWriter(),
            new PayLink.Audit.Application.AuditLogService(db, TimeProvider.System));

        await handler.Handle(new CreateBillerCommand(
            "TESTCO", "Test utility", new Money(5m), new Money(1000m), "[]", true, true,
            ActorReason: "New internet biller", ActorAccountId: admin), default);

        var entry = await db.Set<AuditEntry>().SingleAsync();
        Assert.Equal(AuditActions.BillerCreated, entry.Action);
        Assert.Equal(admin, entry.ActorAccountId);
        Assert.Equal("New internet biller", entry.Reason);
        Assert.Equal(1, await db.Set<Biller>().CountAsync(b => b.Code == "TESTCO"));
    }

    [Fact]
    public async Task DeactivatingABillerWithoutAnActor_IsAuditedAsSystem()
    {
        await using var db = NewDb();
        var audit = new FakeAuditLogger();

        var biller = new Biller("TESTCO", "Test utility", new Money(5m), new Money(1000m), "[]", true, false);
        db.Set<Biller>().Add(biller);
        await db.SaveChangesAsync();

        var handler = new DeactivateBillerCommandHandler(db, new FakeOutboxWriter(), audit);
        await handler.Handle(new DeactivateBillerCommand(biller.Id), default);

        var record = Assert.Single(audit.Records);
        Assert.Equal(AuditActions.BillerDeactivated, record.Action);
        Assert.Equal(AuditActorKinds.System, record.ActorKind);
        Assert.Null(record.ActorAccountId);
    }

    // ---------- Support: refunds ----------

    [Fact]
    public async Task ApprovingARefund_IsAuditedWithTheSupportActorAndTheReason()
    {
        await using var db = NewDb();
        var audit = new FakeAuditLogger();
        var support = Guid.NewGuid();
        var (payment, refund) = await SeedRefundAsync(db);

        var handler = new ReviewRefundHandler(db, new FakeOutboxWriter(), audit);
        await handler.Handle(new ReviewRefundCommand(refund.Id, Approved: true,
            "Customer charged twice", support), default);

        var record = Assert.Single(audit.Records);
        Assert.Equal(AuditActions.RefundApproved, record.Action);
        Assert.Equal(AuditEntityTypes.RefundRequest, record.EntityType);
        Assert.Equal(refund.Id, record.EntityId);
        Assert.Equal(support, record.ActorAccountId);
        Assert.Equal(AuditActorKinds.Support, record.ActorKind);
        Assert.Equal("Customer charged twice", record.Reason);
        Assert.Contains(payment.Id.ToString(), record.Details);
    }

    [Fact]
    public async Task RejectingARefund_IsAuditedToo()
    {
        await using var db = NewDb();
        var audit = new FakeAuditLogger();
        var (_, refund) = await SeedRefundAsync(db);

        var handler = new ReviewRefundHandler(db, new FakeOutboxWriter(), audit);
        await handler.Handle(new ReviewRefundCommand(refund.Id, Approved: false, "Not eligible", Guid.NewGuid()), default);

        var record = Assert.Single(audit.Records);
        Assert.Equal(AuditActions.RefundRejected, record.Action);
        Assert.Equal("Not eligible", record.Reason);
    }

    [Fact]
    public async Task RequestingARefund_IsAuditedAgainstTheCustomer()
    {
        await using var db = NewDb();
        var audit = new FakeAuditLogger();
        var accountId = Guid.NewGuid();
        var payment = CompletedPayment(accountId);
        db.Set<Payment>().Add(payment);
        await db.SaveChangesAsync();

        var handler = new RequestRefundHandler(db, audit);
        await handler.Handle(new RequestRefundCommand(payment.Id, accountId, "Paid the wrong meter"), default);

        var record = Assert.Single(audit.Records);
        Assert.Equal(AuditActions.RefundRequested, record.Action);
        Assert.Equal(accountId, record.ActorAccountId);
        Assert.Equal(AuditActorKinds.Customer, record.ActorKind);
        Assert.Equal("Paid the wrong meter", record.Reason);
    }

    // ---------- helpers ----------

    private static Payment CompletedPayment(Guid accountId)
    {
        var payment = new Payment(accountId, "ELECTRO", new Money(350m), "METER-1");
        payment.MarkFundsHeld();
        payment.MarkSentToBiller();
        payment.MarkCompleted();
        return payment;
    }

    private static async Task<(Payment Payment, RefundRequest Refund)> SeedRefundAsync(TestDbContext db)
    {
        var accountId = Guid.NewGuid();
        var payment = CompletedPayment(accountId);
        db.Set<Payment>().Add(payment);

        var refund = new RefundRequest(payment.Id, accountId, new Money(350m), "Charged twice");
        db.Set<RefundRequest>().Add(refund);

        await db.SaveChangesAsync();
        return (payment, refund);
    }

    private static TestDbContext NewDb() =>
        new(new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private sealed class TestDbContext(DbContextOptions<TestDbContext> options)
        : DbContext(options), IApplicationDbContext
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.ApplyConfiguration(new AuditEntryConfiguration());
            modelBuilder.ApplyConfiguration(new PaymentConfiguration());
            modelBuilder.ApplyConfiguration(new RefundRequestConfiguration());
            modelBuilder.ApplyConfiguration(new BillerConfiguration());
        }
    }

    private sealed class FakeAuditLogger : IAuditLogger
    {
        public List<AuditRecord> Records { get; } = [];

        public void Record(AuditRecord record) => Records.Add(record);
    }

    private sealed class FakeOutboxWriter : IOutboxWriter
    {
        public List<INotification> Events { get; } = [];

        public void Enqueue(INotification integrationEvent) => Events.Add(integrationEvent);
    }
}
