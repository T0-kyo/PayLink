using Moq;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Fees;
using PayLink.PaymentProcessing.Application;
using PayLink.Shared.ValueObjects;
using PayLink.Shared.Exceptions;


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

    [Fact]
    public async Task Handle_AllowedInquiry_ReturnsBillAmountFeeAndTotal()
    {
        var accountId = Guid.NewGuid();
        var catalog = new Mock<IBillerCatalogService>();
        catalog.Setup(c => c.EnsureInquiryAllowedAsync("ELECTRO", "METER-001", It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var gateway = new Mock<IBillerGateway>();
        gateway.Setup(g => g.InquireAsync("ELECTRO", "METER-001", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Money(350.00m));

        var fees = new Mock<IFeeCalculator>();
        fees.Setup(f => f.CalculateFeeAsync("ELECTRO", 350.00m, accountId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(2.50m);

        var handler = new InquireBillHandler(catalog.Object, gateway.Object, fees.Object);

        var result = await handler.Handle(new InquireBillQuery(accountId, "ELECTRO", "METER-001"), CancellationToken.None);

        Assert.Equal(new Money(350.00m), result.BillAmount);
        Assert.Equal(new Money(2.50m), result.Fee);
        Assert.Equal(new Money(352.50m), result.Total);
        catalog.Verify(c => c.EnsureInquiryAllowedAsync("ELECTRO", "METER-001", It.IsAny<CancellationToken>()), Times.Once);
        gateway.Verify(g => g.InquireAsync("ELECTRO", "METER-001", It.IsAny<CancellationToken>()), Times.Once);
        fees.Verify(f => f.CalculateFeeAsync("ELECTRO", 350.00m, accountId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_InquiryNotAllowed_ThrowsWithoutCallingGatewayOrFees()
    {
        var catalog = new Mock<IBillerCatalogService>();
        catalog.Setup(c => c.EnsureInquiryAllowedAsync("NETCO", "SUB-001", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DomainException("Biller 'NETCO' does not support inquiry."));

        var gateway = new Mock<IBillerGateway>();
        var fees = new Mock<IFeeCalculator>();
        var handler = new InquireBillHandler(catalog.Object, gateway.Object, fees.Object);

        var ex = await Assert.ThrowsAsync<DomainException>(
            () => handler.Handle(new InquireBillQuery(Guid.NewGuid(), "NETCO", "SUB-001"), CancellationToken.None));

        Assert.Contains("does not support inquiry", ex.Message);
        gateway.Verify(g => g.InquireAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        fees.Verify(f => f.CalculateFeeAsync(It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_InactiveBiller_ThrowsWithoutCallingGatewayOrFees()
    {
        var catalog = new Mock<IBillerCatalogService>();
        catalog.Setup(c => c.EnsureInquiryAllowedAsync("AQUACO", "ACC-001", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DomainException("Biller 'AQUACO' is currently disabled."));

        var gateway = new Mock<IBillerGateway>();
        var fees = new Mock<IFeeCalculator>();
        var handler = new InquireBillHandler(catalog.Object, gateway.Object, fees.Object);

        var ex = await Assert.ThrowsAsync<DomainException>(
            () => handler.Handle(new InquireBillQuery(Guid.NewGuid(), "AQUACO", "ACC-001"), CancellationToken.None));

        Assert.Contains("disabled", ex.Message);
        gateway.Verify(g => g.InquireAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        fees.Verify(f => f.CalculateFeeAsync(It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
