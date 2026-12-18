using Microsoft.EntityFrameworkCore;
using PayLink.Audit.Application;
using PayLink.Audit.Application.Queries;
using PayLink.Audit.Domain;
using PayLink.Audit.Infrastructure.Persistence.Configurations;
using PayLink.Contracts.Audit;
using PayLink.Contracts.Data;
using PayLink.Shared.Exceptions;

namespace PayLink.Tests.Audit;

public class AuditLogServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Record_AddsAnEntryWithWhoWhenWhatAndWhy()
    {
        var db = NewDb();
        var service = new AuditLogService(db, new FixedClock(Now));
        var paymentId = Guid.NewGuid();
        var actorId = Guid.NewGuid();

        service.Record(new AuditRecord(
            AuditActions.PaymentCompleted,
            AuditEntityTypes.Payment,
            paymentId,
            "Receipt for Sara",
            actorId,
            AuditActorKinds.Customer,
            "{\"amount\":352.50}"));

        // The service never saves on its own; the owning handler does.
        await db.SaveChangesAsync();

        var entry = db.Set<AuditEntry>().Single();

        Assert.Equal(AuditActions.PaymentCompleted, entry.Action);
        Assert.Equal(AuditEntityTypes.Payment, entry.EntityType);
        Assert.Equal(paymentId, entry.EntityId);
        Assert.Equal(actorId, entry.ActorAccountId);
        Assert.Equal(AuditActorKinds.Customer, entry.ActorKind);
        Assert.Equal("Receipt for Sara", entry.Reason);
        Assert.Equal("{\"amount\":352.50}", entry.Details);
        Assert.Equal(Now.UtcDateTime, entry.OccurredAt);
    }

    [Fact]
    public void Record_DoesNotSaveByItself()
    {
        // The entry must ride along with the business change in the same unit of work (FR-25).
        var db = NewDb();
        new AuditLogService(db, new FixedClock(Now))
            .Record(new AuditRecord(AuditActions.BillerUpdated, AuditEntityTypes.Biller, Guid.NewGuid()));

        var tracked = Assert.Single(db.ChangeTracker.Entries<AuditEntry>());
        Assert.Equal(EntityState.Added, tracked.State);
    }

    [Fact]
    public void Record_WithoutAction_Throws()
    {
        var db = NewDb();

        Assert.Throws<DomainException>(() => new AuditLogService(db, new FixedClock(Now))
            .Record(new AuditRecord(" ", AuditEntityTypes.Payment, Guid.NewGuid())));
    }

    [Fact]
    public void Record_WithoutEntityType_Throws()
    {
        var db = NewDb();

        Assert.Throws<DomainException>(() => new AuditLogService(db, new FixedClock(Now))
            .Record(new AuditRecord(AuditActions.PaymentCompleted, "", Guid.NewGuid())));
    }

    [Fact]
    public async Task LongReason_IsTruncatedInsteadOfFailingTheBusinessChange()
    {
        var db = NewDb();
        new AuditLogService(db, new FixedClock(Now))
            .Record(new AuditRecord(AuditActions.RefundRejected, AuditEntityTypes.RefundRequest,
                Guid.NewGuid(), new string('x', AuditEntry.MaxReasonLength + 200)));
        await db.SaveChangesAsync();

        Assert.Equal(AuditEntry.MaxReasonLength, db.Set<AuditEntry>().Single().Reason!.Length);
    }

    [Fact]
    public async Task Query_FiltersByEntityAndActor_AndReturnsNewestFirst()
    {
        var db = NewDb();
        var service = new AuditLogService(db, new SteppingClock(Now));
        var paymentId = Guid.NewGuid();
        var otherPayment = Guid.NewGuid();
        var actor = Guid.NewGuid();

        service.Record(new AuditRecord(AuditActions.FundsHeld, AuditEntityTypes.Payment, paymentId, null, actor));
        service.Record(new AuditRecord(AuditActions.PaymentCompleted, AuditEntityTypes.Payment, paymentId, null, actor));
        service.Record(new AuditRecord(AuditActions.PaymentFailed, AuditEntityTypes.Payment, otherPayment, null, Guid.NewGuid()));
        await db.SaveChangesAsync();

        var handler = new GetAuditEntriesQueryHandler(db);

        var forPayment = await handler.Handle(
            new GetAuditEntriesQuery(null, AuditEntityTypes.Payment, paymentId, null, null, null, null), default);

        Assert.Equal(2, forPayment.Count);
        Assert.Equal(AuditActions.PaymentCompleted, forPayment[0].Action);

        var byActor = await handler.Handle(
            new GetAuditEntriesQuery(null, null, null, actor, null, null, null), default);

        Assert.Equal(2, byActor.Count);

        var byAction = await handler.Handle(
            new GetAuditEntriesQuery(AuditActions.PaymentFailed, null, null, null, null, null, null), default);

        Assert.Single(byAction);
    }

    [Fact]
    public async Task Query_RespectsTheTimeWindow()
    {
        var db = NewDb();
        new AuditLogService(db, new FixedClock(Now))
            .Record(new AuditRecord(AuditActions.PaymentCompleted, AuditEntityTypes.Payment, Guid.NewGuid()));
        await db.SaveChangesAsync();

        var handler = new GetAuditEntriesQueryHandler(db);

        var inside = await handler.Handle(new GetAuditEntriesQuery(
            null, null, null, null, Now.UtcDateTime.AddMinutes(-1), Now.UtcDateTime.AddMinutes(1), null), default);
        var outside = await handler.Handle(new GetAuditEntriesQuery(
            null, null, null, null, Now.UtcDateTime.AddHours(-5), Now.UtcDateTime.AddHours(-4), null), default);

        Assert.Single(inside);
        Assert.Empty(outside);
    }

    private static TestDbContext NewDb() =>
        new(new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private sealed class TestDbContext(DbContextOptions<TestDbContext> options)
        : DbContext(options), IApplicationDbContext
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.ApplyConfiguration(new AuditEntryConfiguration());
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>Moves one second forward on every read, so ordering by time is deterministic.</summary>
    private sealed class SteppingClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow()
        {
            _now = _now.AddSeconds(1);
            return _now;
        }
    }
}
