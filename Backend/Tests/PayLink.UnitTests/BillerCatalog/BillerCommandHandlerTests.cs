using MediatR;
using Microsoft.EntityFrameworkCore;
using PayLink.BillerCatalog.Application.Commands;
using PayLink.BillerCatalog.Domain;
using PayLink.BillerCatalog.Domain.Exceptions;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Data;
using PayLink.Contracts.Outbox;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;


namespace PayLink.UnitTests.BillerCatalog;

public class BillerCommandHandlerTests
{
    private const string RequiredFieldsJson =
        "[{\"name\":\"meterNumber\",\"label\":\"Meter Number\",\"required\":true}]";

    // ==========================================
    // CreateBillerCommandHandler
    // ==========================================

    [Fact]
    public async Task Handle_CreateBiller_WhenValid_CreatesBillerEnqueuesEventAndSaves()
    {
        // Arrange
        await using var db = CreateContext();
        var outbox = new FakeOutboxWriter();
        int eventsAtSave = -1;
        db.OnSave = () => eventsAtSave = outbox.Events.Count;

        var handler = new CreateBillerCommandHandler(db, outbox);

        var command = new CreateBillerCommand(
            Code: "  electro ",
            Name: "Electricity",
            MinAmount: new Money(5m),
            MaxAmount: new Money(10000m),
            RequiredFieldsJson: RequiredFieldsJson,
            SupportsInquiry: true,
            SupportsReconciliation: true,
            ApiVersion: "v1");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        var stored = Assert.Single(db.Set<Biller>().ToList());
        Assert.Equal("ELECTRO", stored.Code);
        Assert.True(stored.Active);
        Assert.Equal(stored.Id, result.Id);

        var expected = new BillerInfo(
            stored.Id,
            "ELECTRO",
            "Electricity",
            "v1",
            new Money(5m),
            new Money(10000m),
            new[] { new RequiredFieldInfo("meterNumber", "Meter Number") },
            SupportsInquiry: true,
            SupportsReconciliation: true,
            Active: true);
        Assert.Equivalent(expected, result, strict: true);

        var evt = Assert.Single(outbox.Events);
        Assert.Equal("Created", evt.Action);
        Assert.Equal(stored.Id, evt.BillerId);
        Assert.Equal("ELECTRO", evt.BillerCode);
        Assert.Equal(1, eventsAtSave);
        Assert.Equal(1, db.SaveCalls);
    }

    [Fact]
    public async Task Handle_CreateBiller_WhenCodeAlreadyExists_ThrowsDomainException()
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller(code: "ELECTRO"));
        db.ResetCounters();
        var outbox = new FakeOutboxWriter();
        var handler = new CreateBillerCommandHandler(db, outbox);

        var command = new CreateBillerCommand(
            "ELECTRO", "Electricity", new Money(5m), new Money(10000m),
            RequiredFieldsJson, true, true);

        // Act & Assert
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(command, CancellationToken.None));

        Assert.Single(db.Set<Biller>().ToList());
        Assert.Empty(outbox.Events);
        Assert.Equal(0, db.SaveCalls);
    }

    [Theory]
    [InlineData("electro")]
    [InlineData("  ELECTRO  ")]
    public async Task Handle_CreateBiller_WhenCodeAlreadyExistsWithDifferentCasingOrWhitespace_ThrowsDomainException(string code)
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller(code: "ELECTRO"));
        db.ResetCounters();
        var outbox = new FakeOutboxWriter();
        var handler = new CreateBillerCommandHandler(db, outbox);

        var command = new CreateBillerCommand(
            code, "Electricity", new Money(5m), new Money(10000m),
            RequiredFieldsJson, true, true);

        // Act & Assert
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(command, CancellationToken.None));
        Assert.Single(db.Set<Biller>().ToList());
        Assert.Empty(outbox.Events);
    }

    [Fact]
    public async Task Handle_CreateBiller_WhenMinAmountGreaterThanMaxAmount_ThrowsDomainException()
    {
        // Arrange
        await using var db = CreateContext();
        var outbox = new FakeOutboxWriter();
        var handler = new CreateBillerCommandHandler(db, outbox);

        var command = new CreateBillerCommand(
            "ELECTRO", "Electricity", new Money(100m), new Money(50m),
            RequiredFieldsJson, true, true);

        // Act & Assert
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(command, CancellationToken.None));
        Assert.Empty(db.Set<Biller>().ToList());
        Assert.Empty(outbox.Events);
    }

    [Fact]
    public async Task Handle_CreateBiller_WhenRequiredFieldsJsonIsEmpty_ThrowsDomainException()
    {
        // Arrange
        await using var db = CreateContext();
        var outbox = new FakeOutboxWriter();
        var handler = new CreateBillerCommandHandler(db, outbox);

        var command = new CreateBillerCommand(
            "ELECTRO", "Electricity", new Money(5m), new Money(10000m),
            "", true, true);

        // Act & Assert
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(command, CancellationToken.None));
        Assert.Empty(outbox.Events);
    }

    [Fact]
    public async Task Handle_CreateBiller_WhenInvalidInput_DoesNotEnqueueEventOrSave()
    {
        // Arrange
        await using var db = CreateContext();
        db.OnSave = () => throw new InvalidOperationException("Save must not be called.");
        var outbox = new FakeOutboxWriter();
        var handler = new CreateBillerCommandHandler(db, outbox);

        var command = new CreateBillerCommand(
            "ELECTRO", "", new Money(5m), new Money(10000m),
            RequiredFieldsJson, true, true);

        // Act & Assert
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(command, CancellationToken.None));
        Assert.Empty(db.Set<Biller>().ToList());
        Assert.Empty(outbox.Events);
        Assert.Equal(0, db.SaveCalls);
    }

    // ==========================================
    // UpdateBillerCommandHandler
    // ==========================================

    [Fact]
    public async Task Handle_UpdateBiller_WhenValid_UpdatesBillerEnqueuesUpdatedEventAndSaves()
    {
        // Arrange
        await using var db = CreateContext();
        var biller = MakeBiller();
        await SeedAsync(db, biller);
        db.ResetCounters();
        var outbox = new FakeOutboxWriter();
        var handler = new UpdateBillerCommandHandler(db, outbox);

        var newFieldsJson = "[{\"name\":\"accountNumber\",\"label\":\"Account Number\",\"required\":true}]";
        var command = new UpdateBillerCommand(
            biller.Id,
            Name: "Electricity Updated",
            MinAmount: new Money(10m),
            MaxAmount: new Money(20000m),
            RequiredFieldsJson: newFieldsJson,
            SupportsInquiry: false,
            SupportsReconciliation: false,
            ApiVersion: "v2");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        var stored = db.Set<Biller>().Single();
        Assert.Equal("Electricity Updated", stored.Name);
        Assert.Equal(10m, stored.MinAmount.Amount);
        Assert.Equal(20000m, stored.MaxAmount.Amount);
        Assert.False(stored.SupportsInquiry);
        Assert.False(stored.SupportsReconciliation);
        Assert.Equal("v2", stored.ApiVersion);

        Assert.Equal("accountNumber", Assert.Single(result.RequiredFields).Name);
        Assert.Equal(1, db.SaveCalls);

        var evt = Assert.Single(outbox.Events);
        Assert.Equal("Updated", evt.Action);
        Assert.Equal(biller.Id, evt.BillerId);
    }

    [Fact]
    public async Task Handle_UpdateBiller_WhenBillerNotFound_ThrowsBillerNotFoundException()
    {
        // Arrange
        await using var db = CreateContext();
        var outbox = new FakeOutboxWriter();
        var handler = new UpdateBillerCommandHandler(db, outbox);

        var command = new UpdateBillerCommand(
            Guid.NewGuid(), "X", new Money(5m), new Money(100m),
            RequiredFieldsJson, true, true, "v1");

        // Act & Assert
        await Assert.ThrowsAsync<BillerNotFoundException>(() => handler.Handle(command, CancellationToken.None));
        Assert.Empty(outbox.Events);
    }

    [Fact]
    public async Task Handle_UpdateBiller_WhenMinAmountGreaterThanMaxAmount_ThrowsDomainException()
    {
        // Arrange
        await using var db = CreateContext();
        var biller = MakeBiller();
        await SeedAsync(db, biller);
        db.ResetCounters();
        var outbox = new FakeOutboxWriter();
        var handler = new UpdateBillerCommandHandler(db, outbox);

        var command = new UpdateBillerCommand(
            biller.Id, "Electricity", new Money(20000m), new Money(10m),
            RequiredFieldsJson, true, true, "v1");

        // Act & Assert
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(command, CancellationToken.None));
        var stored = db.Set<Biller>().Single();
        Assert.Equal(5m, stored.MinAmount.Amount);
        Assert.Equal(10000m, stored.MaxAmount.Amount);
        Assert.Empty(outbox.Events);
        Assert.Equal(0, db.SaveCalls);
    }

    [Fact]
    public async Task Handle_UpdateBiller_WhenValid_DoesNotChangeCode()
    {
        // Arrange
        await using var db = CreateContext();
        var biller = MakeBiller(code: "ELECTRO");
        await SeedAsync(db, biller);
        var outbox = new FakeOutboxWriter();
        var handler = new UpdateBillerCommandHandler(db, outbox);

        var command = new UpdateBillerCommand(
            biller.Id, "New Name", new Money(5m), new Money(10000m),
            RequiredFieldsJson, true, true, "v1");

        // Act
        await handler.Handle(command, CancellationToken.None);

        // Assert
        var stored = db.Set<Biller>().Single();
        Assert.Equal("ELECTRO", stored.Code);
    }

    [Fact]
    public async Task Handle_UpdateBiller_WhenInvalidRequiredFieldsJsonIsEmpty_ThrowsDomainException()
    {
        // Arrange
        await using var db = CreateContext();
        var biller = MakeBiller();
        await SeedAsync(db, biller);
        var outbox = new FakeOutboxWriter();
        var handler = new UpdateBillerCommandHandler(db, outbox);

        var command = new UpdateBillerCommand(
            biller.Id, "Electricity", new Money(5m), new Money(10000m),
            "", true, true, "v1");

        // Act & Assert
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(command, CancellationToken.None));
        Assert.Empty(outbox.Events);
    }

    // ==========================================
    // ActivateBillerCommandHandler
    // ==========================================

    [Fact]
    public async Task Handle_ActivateBiller_WhenInactive_ActivatesEnqueuesActivatedEventAndSaves()
    {
        // Arrange
        await using var db = CreateContext();
        var biller = MakeBiller(active: false);
        await SeedAsync(db, biller);
        db.ResetCounters();
        var outbox = new FakeOutboxWriter();
        var handler = new ActivateBillerCommandHandler(db, outbox);

        // Act
        var result = await handler.Handle(new ActivateBillerCommand(biller.Id), CancellationToken.None);

        // Assert
        Assert.True(result.Active);
        Assert.True(db.Set<Biller>().Single().Active);
        Assert.Equal(1, db.SaveCalls);
        var evt = Assert.Single(outbox.Events);
        Assert.Equal("Activated", evt.Action);
        Assert.Equal(biller.Id, evt.BillerId);
    }

    [Fact]
    public async Task Handle_ActivateBiller_WhenAlreadyActive_StillSavesAndEnqueuesEvent()
    {
        // Arrange
        await using var db = CreateContext();
        var biller = MakeBiller(active: true);
        await SeedAsync(db, biller);
        db.ResetCounters();
        var outbox = new FakeOutboxWriter();
        var handler = new ActivateBillerCommandHandler(db, outbox);

        // Act
        await handler.Handle(new ActivateBillerCommand(biller.Id), CancellationToken.None);

        // Assert
        Assert.Equal(1, db.SaveCalls);
        var evt = Assert.Single(outbox.Events);
        Assert.Equal("Activated", evt.Action);
    }

    [Fact]
    public async Task Handle_ActivateBiller_WhenNotFound_ThrowsBillerNotFoundException()
    {
        // Arrange
        await using var db = CreateContext();
        var outbox = new FakeOutboxWriter();
        var handler = new ActivateBillerCommandHandler(db, outbox);

        // Act & Assert
        await Assert.ThrowsAsync<BillerNotFoundException>(() =>
            handler.Handle(new ActivateBillerCommand(Guid.NewGuid()), CancellationToken.None));
        Assert.Empty(outbox.Events);
    }

    // ==========================================
    // DeactivateBillerCommandHandler
    // ==========================================

    [Fact]
    public async Task Handle_DeactivateBiller_WhenActive_DeactivatesEnqueuesDeactivatedEventAndSaves()
    {
        // Arrange
        await using var db = CreateContext();
        var biller = MakeBiller(active: true);
        await SeedAsync(db, biller);
        db.ResetCounters();
        var outbox = new FakeOutboxWriter();
        var handler = new DeactivateBillerCommandHandler(db, outbox);

        // Act
        var result = await handler.Handle(new DeactivateBillerCommand(biller.Id), CancellationToken.None);

        // Assert
        Assert.False(result.Active);
        Assert.False(db.Set<Biller>().Single().Active);
        Assert.Equal(1, db.SaveCalls);
        var evt = Assert.Single(outbox.Events);
        Assert.Equal("Deactivated", evt.Action);
        Assert.Equal(biller.Id, evt.BillerId);
    }

    [Fact]
    public async Task Handle_DeactivateBiller_WhenAlreadyInactive_StillSavesAndEnqueuesEvent()
    {
        // Arrange
        await using var db = CreateContext();
        var biller = MakeBiller(active: false);
        await SeedAsync(db, biller);
        db.ResetCounters();
        var outbox = new FakeOutboxWriter();
        var handler = new DeactivateBillerCommandHandler(db, outbox);

        // Act
        await handler.Handle(new DeactivateBillerCommand(biller.Id), CancellationToken.None);

        // Assert
        Assert.Equal(1, db.SaveCalls);
        var evt = Assert.Single(outbox.Events);
        Assert.Equal("Deactivated", evt.Action);
    }

    [Fact]
    public async Task Handle_DeactivateBiller_WhenNotFound_ThrowsBillerNotFoundException()
    {
        // Arrange
        await using var db = CreateContext();
        var outbox = new FakeOutboxWriter();
        var handler = new DeactivateBillerCommandHandler(db, outbox);

        // Act & Assert
        await Assert.ThrowsAsync<BillerNotFoundException>(() =>
            handler.Handle(new DeactivateBillerCommand(Guid.NewGuid()), CancellationToken.None));
        Assert.Empty(outbox.Events);
    }

    // ==========================================
    // Helpers
    // ==========================================

    private static TestBillerDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<TestBillerDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new TestBillerDbContext(options);
    }

    private static async Task SeedAsync(TestBillerDbContext db, params Biller[] billers)
    {
        db.Set<Biller>().AddRange(billers);
        await db.SaveChangesAsync();
    }

    private static Biller MakeBiller(
        string code = "ELECTRO",
        string name = "Electricity",
        decimal min = 5m,
        decimal max = 10000m,
        bool supportsInquiry = true,
        bool supportsReconciliation = true,
        bool active = true)
    {
        var biller = new Biller(
            code,
            name,
            new Money(min),
            new Money(max),
            RequiredFieldsJson,
            supportsInquiry,
            supportsReconciliation);

        if (!active)
            biller.Deactivate();

        return biller;
    }

    private sealed class FakeOutboxWriter : IOutboxWriter
    {
        public List<BillerChangedEvent> Events { get; } = [];

        public void Enqueue(INotification integrationEvent)
        {
            if (integrationEvent is BillerChangedEvent billerEvent)
                Events.Add(billerEvent);
        }
    }

    private sealed class TestBillerDbContext(DbContextOptions<TestBillerDbContext> options)
        : DbContext(options), IApplicationDbContext
    {
        public int SaveCalls { get; private set; }
        public Action? OnSave { get; set; }

        public void ResetCounters()
        {
            SaveCalls = 0;
            OnSave = null;
        }

        public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveCalls++;
            OnSave?.Invoke();
            return await base.SaveChangesAsync(cancellationToken);
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Biller>(builder =>
            {
                builder.HasKey(x => x.Id);
                builder.Property(x => x.MinAmount)
                    .HasConversion(m => m.Amount, v => new Money(v));
                builder.Property(x => x.MaxAmount)
                    .HasConversion(m => m.Amount, v => new Money(v));
            });
        }
    }
}