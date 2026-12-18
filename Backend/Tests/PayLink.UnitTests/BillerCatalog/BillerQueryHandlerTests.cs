using Microsoft.EntityFrameworkCore;
using PayLink.BillerCatalog.Application.Queries;
using PayLink.BillerCatalog.Domain;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Data;
using PayLink.Shared.ValueObjects;


namespace PayLink.UnitTests.BillerCatalog;

public class BillerQueryHandlerTests
{
    private const string RequiredFieldsJson =
        "[{\"name\":\"meterNumber\",\"label\":\"Meter Number\",\"required\":true}]";

    // ==========================================
    // GetActiveBillersQueryHandler
    // ==========================================

    [Fact]
    public async Task Handle_GetActiveBillersQuery_WhenMixedBillersExist_ReturnsOnlyActiveOrderedByCode()
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db,
            MakeBiller(code: "ELECTRO", name: "Electricity", active: true),
            MakeBiller(code: "AQUA", name: "Water", active: true),
            MakeBiller(code: "TOPUP", name: "Mobile top-up", supportsInquiry: false, supportsReconciliation: false, active: false));

        var handler = new GetActiveBillersQueryHandler(db);

        // Act
        var result = await handler.Handle(new GetActiveBillersQuery(), CancellationToken.None);

        // Assert
        Assert.Equal(2, result.Count);
        Assert.Equal("AQUA", result[0].Code);
        Assert.Equal("ELECTRO", result[1].Code);
        Assert.All(result, b => Assert.True(b.Active));
    }

    [Fact]
    public async Task Handle_GetActiveBillersQuery_WhenNoActiveBillers_ReturnsEmptyList()
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller(active: false));

        var handler = new GetActiveBillersQueryHandler(db);

        // Act
        var result = await handler.Handle(new GetActiveBillersQuery(), CancellationToken.None);

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public async Task Handle_GetActiveBillersQuery_WhenBillerExists_MapsAllFields()
    {
        // Arrange
        await using var db = CreateContext();
        var biller = MakeBiller();
        await SeedAsync(db, biller);

        var expected = new BillerInfo(
            biller.Id,
            "ELECTRO",
            "Electricity",
            "v1",
            new Money(5m),
            new Money(10000m),
            new[] { new RequiredFieldInfo("meterNumber", "Meter Number") },
            SupportsInquiry: true,
            SupportsReconciliation: true,
            Active: true);

        var handler = new GetActiveBillersQueryHandler(db);

        // Act
        var result = await handler.Handle(new GetActiveBillersQuery(), CancellationToken.None);

        // Assert
        var info = Assert.Single(result);
        Assert.Equivalent(expected, info, strict: true);
    }

    // ==========================================
    // GetAllBillersQueryHandler
    // ==========================================

    [Fact]
    public async Task Handle_GetAllBillersQuery_WhenMixedBillersExist_ReturnsAllIncludingInactiveOrderedByCode()
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db,
            MakeBiller(code: "ELECTRO", name: "Electricity", active: true),
            MakeBiller(code: "AQUA", name: "Water", active: true),
            MakeBiller(code: "TOPUP", name: "Mobile top-up", supportsInquiry: false, supportsReconciliation: false, active: false));

        var handler = new GetAllBillersQueryHandler(db);

        // Act
        var result = await handler.Handle(new GetAllBillersQuery(), CancellationToken.None);

        // Assert
        Assert.Equal(3, result.Count);
        Assert.Equal("AQUA", result[0].Code);
        Assert.Equal("ELECTRO", result[1].Code);
        Assert.Equal("TOPUP", result[2].Code);
        Assert.False(result[2].Active);
    }

    [Fact]
    public async Task Handle_GetAllBillersQuery_WhenNoBillers_ReturnsEmptyList()
    {
        // Arrange
        await using var db = CreateContext();
        var handler = new GetAllBillersQueryHandler(db);

        // Act
        var result = await handler.Handle(new GetAllBillersQuery(), CancellationToken.None);

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public async Task Handle_GetAllBillersQuery_WhenBillerExists_MapsAllFieldsIncludingInactive()
    {
        // Arrange
        await using var db = CreateContext();
        var biller = MakeBiller(active: false);
        await SeedAsync(db, biller);

        var expected = new BillerInfo(
            biller.Id,
            "ELECTRO",
            "Electricity",
            "v1",
            new Money(5m),
            new Money(10000m),
            new[] { new RequiredFieldInfo("meterNumber", "Meter Number") },
            SupportsInquiry: true,
            SupportsReconciliation: true,
            Active: false);

        var handler = new GetAllBillersQueryHandler(db);

        // Act
        var result = await handler.Handle(new GetAllBillersQuery(), CancellationToken.None);

        // Assert
        var info = Assert.Single(result);
        Assert.Equivalent(expected, info, strict: true);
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

    private sealed class TestBillerDbContext(DbContextOptions<TestBillerDbContext> options)
        : DbContext(options), IApplicationDbContext
    {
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