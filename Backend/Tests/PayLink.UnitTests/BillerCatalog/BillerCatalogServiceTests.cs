using Microsoft.EntityFrameworkCore;
using PayLink.BillerCatalog.Application;
using PayLink.BillerCatalog.Domain;
using PayLink.Contracts.Data;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;


namespace PayLink.UnitTests.BillerCatalog;

public class BillerCatalogServiceTests
{
    private const string RequiredFieldsJson =
        "[{\"name\":\"meterNumber\",\"label\":\"Meter Number\",\"required\":true}]";

    // ==========================================
    // GetByCodeAsync
    // ==========================================

    [Fact]
    public async Task GetByCodeAsync_WhenBillerExists_ReturnsMappedBillerInfo()
    {
        // Arrange
        await using var db = CreateContext();
        var biller = MakeBiller();
        await SeedAsync(db, biller);
        var service = new BillerCatalogService(db);

        // Act
        var result = await service.GetByCodeAsync("ELECTRO");

        // Assert
        Assert.NotNull(result);
        Assert.Equal(biller.Id, result!.Id);
        Assert.Equal("ELECTRO", result.Code);
        Assert.Equal("Electricity", result.Name);
        Assert.Equal("v1", result.ApiVersion);
        Assert.Equal(5m, result.MinAmount.Amount);
        Assert.Equal(10000m, result.MaxAmount.Amount);
        Assert.True(result.SupportsInquiry);
        Assert.True(result.SupportsReconciliation);
        Assert.True(result.Active);

        var field = Assert.Single(result.RequiredFields);
        Assert.Equal("meterNumber", field.Name);
        Assert.Equal("Meter Number", field.Label);
    }

    [Theory]
    [InlineData("electro")]
    [InlineData("ELECTRO")]
    [InlineData("  Electro  ")]
    public async Task GetByCodeAsync_WhenBillerCodeHasDifferentCasingOrWhitespace_ReturnsBiller(string code)
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller());
        var service = new BillerCatalogService(db);

        // Act
        var result = await service.GetByCodeAsync(code);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("ELECTRO", result!.Code);
    }

    [Fact]
    public async Task GetByCodeAsync_WhenBillerIsInactive_ReturnsNull()
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller(active: false));
        var service = new BillerCatalogService(db);

        // Act
        var result = await service.GetByCodeAsync("ELECTRO");

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetByCodeAsync_WhenBillerDoesNotExist_ReturnsNull()
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller());
        var service = new BillerCatalogService(db);

        // Act
        var result = await service.GetByCodeAsync("UNKNOWN");

        // Assert
        Assert.Null(result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetByCodeAsync_WhenCodeIsNullOrWhitespace_ReturnsNull(string? invalidCode)
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller());
        var service = new BillerCatalogService(db);

        // Act
        var result = await service.GetByCodeAsync(invalidCode!);

        // Assert
        Assert.Null(result);
    }

    // ==========================================
    // GetActiveBillersAsync
    // ==========================================

    [Fact]
    public async Task GetActiveBillersAsync_WhenMixedBillersExist_ReturnsOnlyActiveOrderedByCode()
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db,
            MakeBiller(code: "TOPUP", name: "Mobile top-up", supportsInquiry: false, supportsReconciliation: false, active: false),
            MakeBiller(code: "ELECTRO", name: "Electricity"),
            MakeBiller(code: "AQUA", name: "Water"));
        var service = new BillerCatalogService(db);

        // Act
        var result = await service.GetActiveBillersAsync();

        // Assert
        Assert.Equal(2, result.Count);
        Assert.Equal("AQUA", result[0].Code);
        Assert.Equal("ELECTRO", result[1].Code);
        Assert.All(result, b => Assert.True(b.Active));
    }

    [Fact]
    public async Task GetActiveBillersAsync_WhenNoActiveBillers_ReturnsEmptyList()
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller(active: false));
        var service = new BillerCatalogService(db);

        // Act
        var result = await service.GetActiveBillersAsync();

        // Assert
        Assert.Empty(result);
    }

    // ==========================================
    // EnsurePaymentAllowedAsync
    // ==========================================

    [Fact]
    public async Task EnsurePaymentAllowedAsync_WhenValid_DoesNotThrow()
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller());
        var service = new BillerCatalogService(db);

        // Act & Assert
        await service.EnsurePaymentAllowedAsync("ELECTRO", new Money(350m), "METER-123");
    }

    [Theory]
    [InlineData(5)]
    [InlineData(10000)]
    public async Task EnsurePaymentAllowedAsync_WhenAmountAtMinOrMax_DoesNotThrow(decimal amount)
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller());
        var service = new BillerCatalogService(db);

        // Act & Assert
        await service.EnsurePaymentAllowedAsync("ELECTRO", new Money(amount), "METER-123");
    }

    [Theory]
    [InlineData("electro")]
    [InlineData("  ELECTRO  ")]
    public async Task EnsurePaymentAllowedAsync_WhenBillerCodeHasDifferentCasing_DoesNotThrow(string code)
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller());
        var service = new BillerCatalogService(db);

        // Act & Assert
        await service.EnsurePaymentAllowedAsync(code, new Money(350m), "METER-123");
    }

    [Fact]
    public async Task EnsurePaymentAllowedAsync_WhenBillerDoesNotExist_ThrowsDomainException()
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller());
        var service = new BillerCatalogService(db);

        // Act & Assert
        await Assert.ThrowsAsync<DomainException>(() =>
            service.EnsurePaymentAllowedAsync("UNKNOWN", new Money(350m), "METER-123"));
    }

    [Fact]
    public async Task EnsurePaymentAllowedAsync_WhenBillerIsInactive_ThrowsDomainException()
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller(active: false));
        var service = new BillerCatalogService(db);

        // Act & Assert
        await Assert.ThrowsAsync<DomainException>(() =>
            service.EnsurePaymentAllowedAsync("ELECTRO", new Money(350m), "METER-123"));
    }

    [Fact]
    public async Task EnsurePaymentAllowedAsync_WhenAmountBelowMin_ThrowsDomainException()
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller());
        var service = new BillerCatalogService(db);

        // Act & Assert
        await Assert.ThrowsAsync<DomainException>(() =>
            service.EnsurePaymentAllowedAsync("ELECTRO", new Money(4.99m), "METER-123"));
    }

    [Fact]
    public async Task EnsurePaymentAllowedAsync_WhenAmountAboveMax_ThrowsDomainException()
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller());
        var service = new BillerCatalogService(db);

        // Act & Assert
        await Assert.ThrowsAsync<DomainException>(() =>
            service.EnsurePaymentAllowedAsync("ELECTRO", new Money(10000.01m), "METER-123"));
    }

    [Fact]
    public async Task EnsurePaymentAllowedAsync_WhenAmountIsNull_ThrowsDomainException()
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller());
        var service = new BillerCatalogService(db);

        // Act & Assert
        await Assert.ThrowsAsync<DomainException>(() =>
            service.EnsurePaymentAllowedAsync("ELECTRO", null!, "METER-123"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task EnsurePaymentAllowedAsync_WhenCustomerReferenceIsNullOrWhitespace_ThrowsDomainException(string? invalidRef)
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller());
        var service = new BillerCatalogService(db);

        // Act & Assert
        await Assert.ThrowsAsync<DomainException>(() =>
            service.EnsurePaymentAllowedAsync("ELECTRO", new Money(350m), invalidRef!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task EnsurePaymentAllowedAsync_WhenBillerCodeIsNullOrWhitespace_ThrowsDomainException(string? invalidCode)
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller());
        var service = new BillerCatalogService(db);

        // Act & Assert
        await Assert.ThrowsAsync<DomainException>(() =>
            service.EnsurePaymentAllowedAsync(invalidCode!, new Money(350m), "METER-123"));
    }

    // ==========================================
    // EnsureInquiryAllowedAsync
    // ==========================================

    [Fact]
    public async Task EnsureInquiryAllowedAsync_WhenValid_DoesNotThrow()
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller());
        var service = new BillerCatalogService(db);

        // Act & Assert
        await service.EnsureInquiryAllowedAsync("ELECTRO", "METER-123");
    }

    [Fact]
    public async Task EnsureInquiryAllowedAsync_WhenBillerDoesNotSupportInquiry_ThrowsDomainException()
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller(code: "TOPUP", name: "Mobile top-up", supportsInquiry: false, supportsReconciliation: false));
        var service = new BillerCatalogService(db);

        // Act & Assert
        await Assert.ThrowsAsync<DomainException>(() =>
            service.EnsureInquiryAllowedAsync("TOPUP", "01012345678"));
    }

    [Fact]
    public async Task EnsureInquiryAllowedAsync_WhenBillerDoesNotExist_ThrowsDomainException()
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller());
        var service = new BillerCatalogService(db);

        // Act & Assert
        await Assert.ThrowsAsync<DomainException>(() =>
            service.EnsureInquiryAllowedAsync("UNKNOWN", "METER-123"));
    }

    [Fact]
    public async Task EnsureInquiryAllowedAsync_WhenBillerIsInactive_ThrowsDomainException()
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller(active: false));
        var service = new BillerCatalogService(db);

        // Act & Assert
        await Assert.ThrowsAsync<DomainException>(() =>
            service.EnsureInquiryAllowedAsync("ELECTRO", "METER-123"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task EnsureInquiryAllowedAsync_WhenCustomerReferenceIsNullOrWhitespace_ThrowsDomainException(string? invalidRef)
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller());
        var service = new BillerCatalogService(db);

        // Act & Assert
        await Assert.ThrowsAsync<DomainException>(() =>
            service.EnsureInquiryAllowedAsync("ELECTRO", invalidRef!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task EnsureInquiryAllowedAsync_WhenBillerCodeIsNullOrWhitespace_ThrowsDomainException(string? invalidCode)
    {
        // Arrange
        await using var db = CreateContext();
        await SeedAsync(db, MakeBiller());
        var service = new BillerCatalogService(db);

        // Act & Assert
        await Assert.ThrowsAsync<DomainException>(() =>
            service.EnsureInquiryAllowedAsync(invalidCode!, "METER-123"));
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
            // Minimal mapping — no HasData seeding so each test controls its own rows.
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