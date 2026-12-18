using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Data;
using PayLink.Contracts.Reconciliation;
using PayLink.PaymentProcessing.Domain;
using PayLink.PaymentProcessing.Infrastructure.Persistence;
using PayLink.PaymentProcessing.Infrastructure.Persistence.Configurations;
using PayLink.Shared.ValueObjects;

namespace PayLink.UnitTests.Reconciliation;

/// <summary>
/// Regression tests for the reconciliation status projection.
/// payments.Status is stored as the enum name (PaymentConfiguration uses HasConversion&lt;string&gt;()),
/// so projecting it with a cast to int made PostgreSQL reject the query (22P02: invalid input syntax
/// for type integer: "Refunded") and every /api/reconciliation/run returned 500. These tests run on a
/// relational provider so the projection is actually translated to SQL - the InMemory provider would
/// evaluate the cast client-side and hide the bug.
/// </summary>
public class PaymentReconciliationReaderStatusTests
{
    private sealed class PaymentsDbContext(DbContextOptions<PaymentsDbContext> options)
        : DbContext(options), IApplicationDbContext
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.ApplyConfiguration(new PaymentConfiguration());
    }

    private static async Task<PaymentsDbContext> CreateDatabaseAsync()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseSqlite(connection)
            .Options;

        var db = new PaymentsDbContext(options);
        await db.Database.EnsureCreatedAsync();
        return db;
    }

    private static Payment CreatePaymentInStatus(PaymentStatus status)
    {
        var payment = new Payment(Guid.NewGuid(), Guid.NewGuid(), "ELECTRO", new Money(350.00m), "METER-001");

        switch (status)
        {
            case PaymentStatus.FundsHeld:
                payment.MarkFundsHeld();
                break;
            case PaymentStatus.Completed:
                payment.MarkFundsHeld();
                payment.MarkSentToBiller();
                payment.MarkCompleted();
                break;
            case PaymentStatus.Unknown:
                payment.MarkFundsHeld();
                payment.MarkSentToBiller();
                payment.MarkUnknown();
                break;
            case PaymentStatus.Refunded:
                payment.MarkFundsHeld();
                payment.MarkSentToBiller();
                payment.MarkCompleted();
                payment.MarkRefunded();
                break;
            case PaymentStatus.Failed:
                payment.MarkFundsHeld();
                payment.MarkSentToBiller();
                payment.MarkFailed("Biller declined.");
                break;
            case PaymentStatus.SentToBiller:
                payment.MarkFundsHeld();
                payment.MarkSentToBiller();
                break;
            case PaymentStatus.Rejected:
                payment.MarkRejected("Fraud check failed.");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(status), status, "Not used by this test.");
        }

        return payment;
    }

    [Theory]
    [InlineData(PaymentStatus.Rejected)]
    [InlineData(PaymentStatus.FundsHeld)]
    [InlineData(PaymentStatus.SentToBiller)]
    [InlineData(PaymentStatus.Completed)]
    [InlineData(PaymentStatus.Failed)]
    [InlineData(PaymentStatus.Unknown)]
    [InlineData(PaymentStatus.Refunded)]
    public async Task GetByIdAsync_ReadsStoredStatusNameAndMapsItToRecordStatus(PaymentStatus status)
    {
        await using var db = await CreateDatabaseAsync();

        var payment = CreatePaymentInStatus(status);
        db.Set<Payment>().Add(payment);
        await db.SaveChangesAsync();

        var reader = new EfPaymentReconciliationReader(db);

        var record = await reader.GetByIdAsync(payment.Id);

        Assert.NotNull(record);
        Assert.Equal(status.ToString(), record!.Status.ToString());
    }

    [Theory]
    [InlineData(PaymentStatus.Completed)]
    [InlineData(PaymentStatus.Refunded)]
    public async Task GetPaymentsInWindowAsync_ReadsStoredStatusNameAndMapsItToRecordStatus(PaymentStatus status)
    {
        await using var db = await CreateDatabaseAsync();

        var payment = CreatePaymentInStatus(status);
        db.Set<Payment>().Add(payment);
        await db.SaveChangesAsync();

        var reader = new EfPaymentReconciliationReader(db);

        var records = await reader.GetPaymentsInWindowAsync(
            "ELECTRO",
            DateTime.UtcNow.AddHours(-1),
            DateTime.UtcNow.AddHours(1));

        var record = Assert.Single(records);
        Assert.Equal(payment.Id, record.PaymentId);
        Assert.Equal(status.ToString(), record.Status.ToString());
        Assert.Equal(350.00m, record.Amount);
    }

    [Fact]
    public async Task GetByIdAsync_UnknownPayment_IsNotReportedAsInitiated()
    {
        // The old int cast collapsed every stored name to 0 (Initiated) on a provider that tolerates
        // it; assert explicitly that a non-first enum member survives the round trip.
        await using var db = await CreateDatabaseAsync();

        var payment = CreatePaymentInStatus(PaymentStatus.Refunded);
        db.Set<Payment>().Add(payment);
        await db.SaveChangesAsync();

        var reader = new EfPaymentReconciliationReader(db);

        var record = await reader.GetByIdAsync(payment.Id);

        Assert.NotNull(record);
        Assert.NotEqual(PaymentRecordStatus.Initiated, record!.Status);
        Assert.Equal(PaymentRecordStatus.Refunded, record.Status);
    }
}
