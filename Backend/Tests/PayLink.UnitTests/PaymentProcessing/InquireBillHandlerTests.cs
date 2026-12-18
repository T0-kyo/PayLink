using Moq;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Fees;
using PayLink.PaymentProcessing.Application;
using PayLink.Shared.ValueObjects;

namespace PayLink.UnitTests.PaymentProcessing;

public sealed class InquireBillHandlerTests
{
    [Fact]
    public async Task Handle_QueriesBillerAndCalculatesFeeAndTotal()
    {
        var accountId = Guid.NewGuid();
        var biller = new Mock<IBillerGateway>();
        biller.Setup(x => x.InquireAsync("ELECTRO", "METER-123", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Money(350.00m));

        var fees = new Mock<IFeeCalculator>();
        fees.Setup(x => x.CalculateFeeAsync("ELECTRO", 350.00m, accountId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(2.50m);

        var handler = new InquireBillHandler(biller.Object, fees.Object);
        var result = await handler.Handle(new InquireBillQuery("electro", " METER-123 ", accountId), CancellationToken.None);

        Assert.Equal("ELECTRO", result.BillerCode);
        Assert.Equal("METER-123", result.CustomerReference);
        Assert.Equal(350.00m, result.Amount);
        Assert.Equal(2.50m, result.Fee);
        Assert.Equal(352.50m, result.Total);
    }
}
