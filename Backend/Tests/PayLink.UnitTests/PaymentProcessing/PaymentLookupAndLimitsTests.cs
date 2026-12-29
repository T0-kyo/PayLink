using Microsoft.Extensions.Options;
using PayLink.PaymentProcessing.Application;
using PayLink.PaymentProcessing.Configurations;
using PayLink.PaymentProcessing.Domain;
using PayLink.Shared.Exceptions;
using PayLink.UnitTests.Support;

namespace PayLink.UnitTests.PaymentProcessing;

public class PaymentLookupAndLimitsTests
{
    [Fact]
    public async Task GetPaymentByReference_FindsByGuidIdAndIncludesRefundsAndAuditUrl()
    {
        var payment = new Payment(Guid.NewGuid(), "ELECTRO", 350m, "METER-100");
        payment.SetFee(2.50m);
        payment.MarkFundsHeld();
        payment.MarkSentToBiller();
        payment.MarkCompleted();
        payment.SetBillerReference("EXT-999");

        var refund = new RefundRequest(payment.Id, payment.AccountId, 350m, "Double bill");

        var db = new FakeDbContext()
            .RegisterSet(new List<Payment> { payment })
            .RegisterSet(new List<RefundRequest> { refund });

        var handler = new GetPaymentByReferenceHandler(db);
        var result = await handler.Handle(new GetPaymentByReferenceQuery(payment.Id.ToString()), CancellationToken.None);

        Assert.Equal(payment.Id, result.Id);
        Assert.Equal("EXT-999", result.BillerReference);
        Assert.Equal(352.50m, result.Total);
        Assert.Equal("Completed", result.Status);
        Assert.Single(result.Refunds);
        Assert.Equal($"/api/audit?entityType=Payment&entityId={payment.Id}", result.AuditHistoryUrl);
    }

    [Fact]
    public async Task GetPaymentByReference_FindsByBillerReference()
    {
        var payment = new Payment(Guid.NewGuid(), "ELECTRO", 200m, "METER-200");
        payment.SetBillerReference("BILLER-REF-42");

        var db = new FakeDbContext()
            .RegisterSet(new List<Payment> { payment })
            .RegisterSet(new List<RefundRequest>());

        var handler = new GetPaymentByReferenceHandler(db);
        var result = await handler.Handle(new GetPaymentByReferenceQuery("BILLER-REF-42"), CancellationToken.None);

        Assert.Equal(payment.Id, result.Id);
        Assert.Equal("BILLER-REF-42", result.BillerReference);
    }

    [Fact]
    public async Task GetPaymentByReference_UnknownReference_ThrowsNotFoundException()
    {
        var db = new FakeDbContext()
            .RegisterSet(new List<Payment>())
            .RegisterSet(new List<RefundRequest>());

        var handler = new GetPaymentByReferenceHandler(db);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            handler.Handle(new GetPaymentByReferenceQuery("MISSING-REF"), CancellationToken.None));
    }

    [Fact]
    public void FraudSettingsStore_Update_AppliesNewLimitsImmediately()
    {
        var store = new FraudSettingsStore(Options.Create(new FraudSettings
        {
            MaxPaymentsPerMinute = 5,
            BasicDailyLimit = 5000m,
            VerifiedDailyLimit = 30000m,
            TimeZoneId = "Africa/Cairo"
        }));

        var updated = store.Update(10, 8000m, 50000m);

        Assert.Equal(10, updated.MaxPaymentsPerMinute);
        Assert.Equal(8000m, updated.BasicDailyLimit);
        Assert.Equal(50000m, updated.VerifiedDailyLimit);
        Assert.Equal("Africa/Cairo", updated.TimeZoneId);
        Assert.Equal(updated, store.Current);
    }

    [Theory]
    [InlineData(0, 5000, 30000)]
    [InlineData(5, 0, 30000)]
    [InlineData(5, 10000, 5000)]
    public void FraudSettingsStore_Update_RejectsInvalidLimits(int velocity, decimal basic, decimal verified)
    {
        var store = new FraudSettingsStore(Options.Create(new FraudSettings()));

        Assert.Throws<DomainException>(() => store.Update(velocity, basic, verified));
    }
}
