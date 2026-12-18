using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PayLink.BillerIntegration.Infrastructure.Settlement;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Data;
using PayLink.Contracts.Payments;
using PayLink.Contracts.Reconciliation;
using PayLink.Reconciliation.Application;
using PayLink.Reconciliation.Configurations;
using PayLink.Reconciliation.Domain;
using PayLink.Reconciliation.Infrastructure.Persistence.Configurations;

namespace PayLink.Tests.Reconciliation;

public class ReconciliationServiceTests
{
    private static readonly DateOnly BusinessDate = new(2026, 12, 16);
    private static readonly DateTime CreatedAtUtc = new(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);

    // ---------- FR-26: agreement ----------

    [Fact]
    public async Task CompletedPaymentListedAsPaid_IsMatched()
    {
        var payment = NewPayment(350m, PaymentRecordStatus.Completed);
        var harness = NewHarness(payment, ElectroCoFile(Line(payment.PaymentId, 350m, "Paid")));

        var result = await harness.Service.RunAsync("ELECTRO", BusinessDate);

        Assert.Equal(1, result.MatchedCount);
        Assert.Equal(0, result.DiscrepancyCount);
        Assert.Empty(harness.Callbacks.Calls);
        Assert.Equal(SettlementFileStatus.Reconciled, result.Status);
    }

    // ---------- FR-26: Unknown resolved by the settlement file ----------

    [Fact]
    public async Task UnknownPaymentListedAsPaid_IsFinalizedToCompleted()
    {
        var payment = NewPayment(350m, PaymentRecordStatus.Unknown);
        var harness = NewHarness(payment, ElectroCoFile(Line(payment.PaymentId, 350m, "Paid")));

        var result = await harness.Service.RunAsync("ELECTRO", BusinessDate);

        Assert.Equal(1, result.FinalizedCompletedCount);
        var call = Assert.Single(harness.Callbacks.Calls);
        Assert.Equal(payment.PaymentId, call.PaymentId);
        Assert.Equal(BillerPaymentOutcome.Completed, call.Outcome);
        Assert.Equal(PaymentRecordStatus.Completed, harness.Reader.Get(payment.PaymentId)!.Status);
    }

    [Fact]
    public async Task UnknownPaymentRefusedInFile_IsFailedAndRefunded()
    {
        var payment = NewPayment(200m, PaymentRecordStatus.Unknown);
        var harness = NewHarness(payment, ElectroCoFile(Line(payment.PaymentId, 200m, "Failed")));

        var result = await harness.Service.RunAsync("ELECTRO", BusinessDate);

        Assert.Equal(1, result.FinalizedFailedCount);
        var call = Assert.Single(harness.Callbacks.Calls);
        Assert.Equal(BillerPaymentOutcome.Failed, call.Outcome);
        Assert.Equal(PaymentRecordStatus.Refunded, harness.Reader.Get(payment.PaymentId)!.Status);
    }

    [Fact]
    public async Task UnknownPaymentMissingFromFile_IsFailedAndRefunded()
    {
        var payment = NewPayment(500m, PaymentRecordStatus.Unknown);

        // The file has a data row, but not this payment (an empty file is refused outright).
        var harness = NewHarness(payment, ElectroCoFile(Line(Guid.NewGuid(), 100m, "Paid")));

        var result = await harness.Service.RunAsync("ELECTRO", BusinessDate);

        Assert.Equal(1, result.RefundedCount);
        var call = Assert.Single(harness.Callbacks.Calls);
        Assert.Equal(BillerPaymentOutcome.Failed, call.Outcome);
        Assert.Contains("Not found in the ELECTRO settlement file", call.FailureReason);
        Assert.Equal(PaymentRecordStatus.Refunded, harness.Reader.Get(payment.PaymentId)!.Status);
    }

    // ---------- Hard case 7 ----------

    [Fact]
    public async Task PaymentFailedInPayLinkButPaidInFile_IsFlaggedAndLeftAlone()
    {
        var payment = NewPayment(350m, PaymentRecordStatus.Failed);
        var harness = NewHarness(payment, ElectroCoFile(Line(payment.PaymentId, 350m, "Paid")));

        var result = await harness.Service.RunAsync("ELECTRO", BusinessDate);

        Assert.Equal(1, result.DiscrepancyCount);
        Assert.Empty(harness.Callbacks.Calls);
        Assert.Equal(PaymentRecordStatus.Failed, harness.Reader.Get(payment.PaymentId)!.Status);

        var item = await harness.Db.Set<ReconciliationItem>().SingleAsync();
        Assert.Equal(ReconciliationItemKind.StatusMismatch, item.Kind);
        Assert.True(item.IsDiscrepancy);
        Assert.Equal(payment.PaymentId, item.PaymentId);
    }

    [Fact]
    public async Task CompletedPaymentMissingFromFile_IsFlagged()
    {
        var payment = NewPayment(350m, PaymentRecordStatus.Completed);

        // The file has a data row, but not this payment (an empty file is refused outright).
        var harness = NewHarness(payment, ElectroCoFile(Line(Guid.NewGuid(), 100m, "Paid")));

        var result = await harness.Service.RunAsync("ELECTRO", BusinessDate);

        // Two discrepancies: the completed payment is missing, and the file lists a reference
        // PayLink does not know.
        Assert.Equal(2, result.DiscrepancyCount);
        var item = await harness.Db.Set<ReconciliationItem>()
            .SingleAsync(i => i.Kind == ReconciliationItemKind.CompletedNotInSettlement);
        Assert.True(item.IsDiscrepancy);
    }

    [Fact]
    public async Task AmountMismatch_IsFlaggedAndNeverFinalized()
    {
        var payment = NewPayment(350m, PaymentRecordStatus.Unknown);
        var harness = NewHarness(payment, ElectroCoFile(Line(payment.PaymentId, 300m, "Paid")));

        var result = await harness.Service.RunAsync("ELECTRO", BusinessDate);

        Assert.Equal(1, result.DiscrepancyCount);
        Assert.Empty(harness.Callbacks.Calls);
        Assert.Equal(PaymentRecordStatus.Unknown, harness.Reader.Get(payment.PaymentId)!.Status);

        var item = await harness.Db.Set<ReconciliationItem>().SingleAsync();
        Assert.Equal(ReconciliationItemKind.AmountMismatch, item.Kind);
    }

    [Fact]
    public async Task ReferencePayLinkDoesNotKnow_IsFlagged()
    {
        var harness = NewHarness(null, ElectroCoFile(Line(Guid.NewGuid(), 120m, "Paid")));

        var result = await harness.Service.RunAsync("ELECTRO", BusinessDate);

        Assert.Equal(1, result.DiscrepancyCount);
        var item = await harness.Db.Set<ReconciliationItem>().SingleAsync();
        Assert.Equal(ReconciliationItemKind.UnknownReference, item.Kind);
    }

    // ---------- Runs, idempotency, failures ----------

    [Fact]
    public async Task SecondRunForTheSameDay_IsSkipped()
    {
        var payment = NewPayment(350m, PaymentRecordStatus.Completed);
        var harness = NewHarness(payment, ElectroCoFile(Line(payment.PaymentId, 350m, "Paid")));

        await harness.Service.RunAsync("ELECTRO", BusinessDate);
        var second = await harness.Service.RunAsync("ELECTRO", BusinessDate);

        Assert.True(second.AlreadyReconciled);
        Assert.Equal(1, await harness.Db.Set<SettlementFile>().CountAsync());
        Assert.Single(await harness.Db.Set<ReconciliationItem>().ToListAsync());
    }

    [Fact]
    public async Task BillerFileUnavailable_IsRecordedAsFailedRun()
    {
        var harness = NewHarness(null, content: null);

        var result = await harness.Service.RunAsync("ELECTRO", BusinessDate);

        Assert.Equal(SettlementFileStatus.Failed, result.Status);
        Assert.NotNull(result.Error);

        var file = await harness.Db.Set<SettlementFile>().SingleAsync();
        Assert.Equal(SettlementFileStatus.Failed, file.Status);
        Assert.Empty(harness.Callbacks.Calls);
    }

    [Fact]
    public async Task EmptySettlementFile_IsRefusedAndFlagged()
    {
        var payment = NewPayment(500m, PaymentRecordStatus.Unknown);
        var harness = NewHarness(payment, ElectroCoFile());

        var result = await harness.Service.RunAsync("ELECTRO", BusinessDate);

        Assert.Equal(SettlementFileStatus.Failed, result.Status);
        Assert.Contains("no data rows", result.Error);

        // Nothing was finalized: an empty file must never fail and refund an Unknown payment.
        Assert.Empty(harness.Callbacks.Calls);
        Assert.Equal(PaymentRecordStatus.Unknown, harness.Reader.Get(payment.PaymentId)!.Status);
        Assert.Empty(await harness.Db.Set<ReconciliationItem>().ToListAsync());

        var file = await harness.Db.Set<SettlementFile>().SingleAsync();
        Assert.Equal(SettlementFileStatus.Failed, file.Status);
        Assert.Contains("no data rows", file.ErrorMessage);
    }

    [Fact]
    public async Task RepeatedEmptySettlementFile_KeepsOneFailedRowForTheDay()
    {
        var harness = NewHarness(NewPayment(500m, PaymentRecordStatus.Unknown), ElectroCoFile());

        await harness.Service.RunAsync("ELECTRO", BusinessDate);
        var second = await harness.Service.RunAsync("ELECTRO", BusinessDate);

        Assert.Equal(SettlementFileStatus.Failed, second.Status);
        Assert.Single(await harness.Db.Set<SettlementFile>().ToListAsync());
    }

    [Fact]
    public async Task MalformedSettlementFile_IsRefusedAndFlagged()
    {
        var payment = NewPayment(350m, PaymentRecordStatus.Unknown);
        var harness = NewHarness(payment, ElectroCoFile("not-a-guid,only-two-columns"));

        var result = await harness.Service.RunAsync("ELECTRO", BusinessDate);

        Assert.Equal(SettlementFileStatus.Failed, result.Status);
        Assert.Contains("malformed", result.Error);
        Assert.Empty(harness.Callbacks.Calls);
        Assert.Equal(PaymentRecordStatus.Unknown, harness.Reader.Get(payment.PaymentId)!.Status);
    }

    [Fact]
    public async Task BillerWithoutSettlementFormat_IsRejected()
    {
        var harness = NewHarness(null, ElectroCoFile());

        await Assert.ThrowsAsync<PayLink.Shared.Exceptions.DomainException>(
            () => harness.Service.RunAsync("AQUA", BusinessDate));
    }

    [Fact]
    public async Task SettledLinesAndItems_AreStoredWithExactAmounts()
    {
        var payment = NewPayment(1234.56m, PaymentRecordStatus.Completed);
        var harness = NewHarness(payment, ElectroCoFile(Line(payment.PaymentId, 1234.56m, "Paid")));

        await harness.Service.RunAsync("ELECTRO", BusinessDate);

        var line = await harness.Db.Set<SettlementLine>().SingleAsync();
        Assert.Equal(1234.56m, line.Amount!.Amount);
        Assert.True(line.IsPaid);
        Assert.Equal(payment.PaymentId, line.MatchedPaymentId);
    }

    // ---------- helpers ----------

    private static PaymentRecord NewPayment(decimal amount, PaymentRecordStatus status) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "ELECTRO", amount, 2.50m, status, null, CreatedAtUtc);

    private static string Line(Guid paymentId, decimal amount, string status) =>
        $"{paymentId},METER-1,{amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)},{status}";

    private static string ElectroCoFile(params string[] lines) =>
        "Reference,MeterNumber,Amount,Status\n" + string.Join('\n', lines);

    private static Harness NewHarness(PaymentRecord? payment, string? content)
    {
        var db = new TestDbContext(new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

        var reader = new FakePaymentReader(payment);
        var callbacks = new FakePaymentCallbackService(reader);
        var gateway = new FakeSettlementGateway(content);

        var service = new ReconciliationService(
            db,
            gateway,
            new SettlementFileParser(),
            reader,
            callbacks,
            Options.Create(new ReconciliationSettings
            {
                TimeZoneId = "Africa/Cairo",
                BatchSize = 500
            }),
            new FixedClock(new DateTimeOffset(2026, 12, 17, 0, 30, 0, TimeSpan.Zero)),
            NullLogger<ReconciliationService>.Instance);

        return new Harness(db, service, reader, callbacks);
    }

    private sealed record Harness(
        TestDbContext Db,
        ReconciliationService Service,
        FakePaymentReader Reader,
        FakePaymentCallbackService Callbacks);

    private sealed class TestDbContext(DbContextOptions<TestDbContext> options)
        : DbContext(options), IApplicationDbContext
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.ApplyConfiguration(new SettlementFileConfiguration());
            modelBuilder.ApplyConfiguration(new SettlementLineConfiguration());
            modelBuilder.ApplyConfiguration(new ReconciliationItemConfiguration());
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeSettlementGateway(string? content) : ISettlementGateway
    {
        public Task<string> FetchSettlementFileAsync(string billerCode, DateTime date, CancellationToken ct = default) =>
            content is null
                ? Task.FromException<string>(new InvalidOperationException("Biller settlement endpoint is down."))
                : Task.FromResult(content);
    }

    private sealed class FakePaymentReader(PaymentRecord? payment) : IPaymentReconciliationReader
    {
        private readonly List<PaymentRecord> _payments = payment is null ? [] : [payment];

        public PaymentRecord? Get(Guid paymentId) => _payments.FirstOrDefault(p => p.PaymentId == paymentId);

        public void Apply(Guid paymentId, PaymentRecordStatus status)
        {
            var index = _payments.FindIndex(p => p.PaymentId == paymentId);

            if (index >= 0)
                _payments[index] = _payments[index] with { Status = status };
        }

        public Task<IReadOnlyList<PaymentRecord>> GetPaymentsInWindowAsync(
            string billerCode,
            DateTime fromUtc,
            DateTime toUtc,
            CancellationToken ct = default)
        {
            IReadOnlyList<PaymentRecord> found = _payments
                .Where(p => p.BillerCode.Equals(billerCode, StringComparison.OrdinalIgnoreCase))
                .Where(p => p.CreatedAt >= fromUtc && p.CreatedAt < toUtc)
                .ToList();

            return Task.FromResult(found);
        }

        public Task<PaymentRecord?> GetByIdAsync(Guid paymentId, CancellationToken ct = default) =>
            Task.FromResult(Get(paymentId));
    }

    private sealed class FakePaymentCallbackService(FakePaymentReader reader) : IPaymentCallbackService
    {
        public List<CallbackCall> Calls { get; } = [];

        public Task HandleBillerCallbackAsync(
            Guid paymentId,
            BillerPaymentOutcome outcome,
            string? externalReference = null,
            string? failureReason = null,
            CancellationToken ct = default)
        {
            Calls.Add(new CallbackCall(paymentId, outcome, failureReason));

            reader.Apply(paymentId, outcome == BillerPaymentOutcome.Completed
                ? PaymentRecordStatus.Completed
                : PaymentRecordStatus.Refunded);

            return Task.CompletedTask;
        }
    }

    private sealed record CallbackCall(Guid PaymentId, BillerPaymentOutcome Outcome, string? FailureReason);
}
