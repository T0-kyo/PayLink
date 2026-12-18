using PayLink.Contracts.Reconciliation;
using PayLink.PaymentProcessing.Domain;

namespace PayLink.UnitTests.Reconciliation;

public class PaymentStatusProjectionTests
{
    [Fact]
    public void PaymentStatus_MapsOneToOneWithPaymentRecordStatus()
    {
        var paymentValues = Enum.GetValues<PaymentStatus>();
        var projectionValues = Enum.GetValues<PaymentRecordStatus>();

        Assert.Equal(paymentValues.Length, projectionValues.Length);

        foreach (var status in paymentValues)
        {
            var projected = (PaymentRecordStatus)(int)status;
            Assert.True(Enum.IsDefined(projected), $"PaymentStatus.{status} ({(int)status}) is not defined in PaymentRecordStatus.");
            Assert.Equal(status.ToString(), projected.ToString());
        }
    }
}
