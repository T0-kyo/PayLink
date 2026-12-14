using Moq;
using PayLink.BillerIntegration.Application;
using PayLink.BillerIntegration.Domain.Exceptions;
using PayLink.BillerIntegration.Infrastructure;
using PayLink.BillerIntegration.Infrastructure.Adapters;
using PayLink.Contracts.Billers;
using PayLink.Shared.ValueObjects;


namespace PayLink.UnitTests.BillerIntegration;

public class BillerGatewayTests
{
    [Fact]
    public async Task InquireAsync_WhenCalled_CallsInquiryAdapter()
    {
        // Arrange
        var mockInquiryAdapter = new Mock<IInquiryAdapter>();
        mockInquiryAdapter.Setup(x => x.BillerCode).Returns("ELECTRO");
        mockInquiryAdapter
            .Setup(x => x.InquireAsync("METER-123", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Money(350.00m));

        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter>(),
            new List<IInquiryAdapter> { mockInquiryAdapter.Object },
            new List<ISettlementAdapter>());

        var gateway = new BillerGateway(factory);

        // Act
        var result = await gateway.InquireAsync("ELECTRO", "METER-123");

        // Assert
        Assert.Equal(new Money(350.00m), result);
        mockInquiryAdapter.Verify(
            x => x.InquireAsync("METER-123", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task InquireAsync_WhenBillerIsNotSupported_ThrowsException()
    {
        // Arrange
        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter>(),
            new List<IInquiryAdapter>(),
            new List<ISettlementAdapter>());

        var gateway = new BillerGateway(factory);

        // Act & Assert
        await Assert.ThrowsAsync<BillerNotSupportedException>(
            () => gateway.InquireAsync("TOPUP", "01012345678"));
    }

    [Fact]
    public async Task PayAsync_WhenCalled_CallsPaymentAdapter()
    {
        // Arrange
        var paymentId = Guid.NewGuid();
        var expectedResult = new BillerPaymentResult(BillerPaymentOutcome.Completed, "EXT-12345");

        var mockPaymentAdapter = new Mock<IBillerAdapter>();
        mockPaymentAdapter.Setup(x => x.BillerCode).Returns("ELECTRO");
        mockPaymentAdapter
            .Setup(x => x.PayAsync(paymentId, "METER-123", new Money(350.00m), It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedResult);

        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter> { mockPaymentAdapter.Object },
            new List<IInquiryAdapter>(),
            new List<ISettlementAdapter>());

        var gateway = new BillerGateway(factory);

        // Act
        var result = await gateway.PayAsync(paymentId, "ELECTRO", "METER-123", new Money(350.00m));

        // Assert
        Assert.Equal(BillerPaymentOutcome.Completed, result.Outcome);
        Assert.Equal("EXT-12345", result.ExternalReference);
        mockPaymentAdapter.Verify(
            x => x.PayAsync(paymentId, "METER-123", new Money(350.00m), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task PayAsync_WhenBillerIsNotSupported_ThrowsException()
    {
        // Arrange
        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter>(),
            new List<IInquiryAdapter>(),
            new List<ISettlementAdapter>());

        var gateway = new BillerGateway(factory);

        // Act & Assert
        await Assert.ThrowsAsync<BillerNotSupportedException>(
            () => gateway.PayAsync(Guid.NewGuid(), "UNKNOWN", "METER-123", new Money(350.00m)));
    }

    [Fact]
    public async Task FetchSettlementFileAsync_WhenCalled_CallsSettlementAdapter()
    {
        // Arrange
        var date = new DateTime(2026, 12, 12);
        var expectedCsv = "Reference,MeterNumber,Amount,Status\nEXT-1111,12345,350.00,Paid";

        var mockSettlementAdapter = new Mock<ISettlementAdapter>();
        mockSettlementAdapter.Setup(x => x.BillerCode).Returns("ELECTRO");
        mockSettlementAdapter
            .Setup(x => x.GetSettlementFileAsync(date, It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedCsv);

        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter>(),
            new List<IInquiryAdapter>(),
            new List<ISettlementAdapter> { mockSettlementAdapter.Object });

        var gateway = new BillerGateway(factory);

        // Act
        var result = await gateway.FetchSettlementFileAsync("ELECTRO", date);

        // Assert
        Assert.Equal(expectedCsv, result);
        mockSettlementAdapter.Verify(
            x => x.GetSettlementFileAsync(date, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task FetchSettlementFileAsync_WhenBillerIsNotSupported_ThrowsException()
    {
        // Arrange
        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter>(),
            new List<IInquiryAdapter>(),
            new List<ISettlementAdapter>());

        var gateway = new BillerGateway(factory);

        // Act & Assert
        await Assert.ThrowsAsync<BillerNotSupportedException>(
            () => gateway.FetchSettlementFileAsync("AQUA", new DateTime(2026, 12, 12)));
    }
}