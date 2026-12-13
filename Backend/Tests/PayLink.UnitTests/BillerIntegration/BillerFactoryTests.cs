using Moq;
using PayLink.BillerIntegration.Domain.Exceptions;
using PayLink.BillerIntegration.Infrastructure;
using PayLink.BillerIntegration.Infrastructure.Adapters;
using PayLink.Contracts.Billers;


namespace PayLink.UnitTests.BillerIntegration;

public class BillerFactoryTests
{
    [Fact]
    public void GetPaymentAdapter_WhenBillerIsElectroCo_ReturnsAdapter()
    {
        // Arrange
        var mockElectro = new Mock<IBillerAdapter>();
        mockElectro.Setup(x => x.BillerCode).Returns("ELECTRO");

        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter> { mockElectro.Object }, 
            new List<IInquiryAdapter>(), 
            new List<ISettlementAdapter>());


        // Act
        var result = factory.GetPaymentAdapter("ELECTRO");


        // Assert
        Assert.Equal(mockElectro.Object, result);
    }

    [Fact]
    public void GetInquiryAdapter_WhenBillerIsAquaCo_ReturnsAdapter()
    {
        // Arrange
        var mockAqua = new Mock<IInquiryAdapter>();
        mockAqua.Setup(x => x.BillerCode).Returns("AQUA");

        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter>(), 
            new List<IInquiryAdapter> { mockAqua.Object }, 
            new List<ISettlementAdapter>());


        // Act
        var result = factory.GetInquiryAdapter("AQUA");


        // Assert
        Assert.Equal(mockAqua.Object, result);
    }

    [Fact]
    public void GetSettlementAdapter_WhenBillerIsElectroCo_ReturnsAdapter()
    {
        // Arrange
        var mockElectro = new Mock<ISettlementAdapter>();
        mockElectro.Setup(x => x.BillerCode).Returns("ELECTRO");

        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter>(), 
            new List<IInquiryAdapter>(), 
            new List<ISettlementAdapter> { mockElectro.Object });


        // Act
        var result = factory.GetSettlementAdapter("ELECTRO");


        // Assert
        Assert.Equal(mockElectro.Object, result);
    }

    [Fact]
    public void GetInquiryAdapter_WhenBillerDoesNotSupportInquiry_ThrowsException()
    {
        // Arrange (Empty inquiry list simulates a biller like TopUpNet)
        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter>(), 
            new List<IInquiryAdapter>(), 
            new List<ISettlementAdapter>());


        // Act & Assert
        Assert.Throws<BillerNotSupportedException>(() => factory.GetInquiryAdapter("TOPUP"));
    }

    [Fact]
    public void GetSettlementAdapter_WhenBillerDoesNotSupportSettlement_ThrowsException()
    {
        // Arrange (Empty settlement list simulates a biller like AquaCo)
        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter>(), 
            new List<IInquiryAdapter>(), 
            new List<ISettlementAdapter>());


        // Act & Assert
        Assert.Throws<BillerNotSupportedException>(() => factory.GetSettlementAdapter("AQUA"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void GetPaymentAdapter_WhenBillerCodeIsInvalid_ThrowsException(string? invalidCode)
    {
        // Arrange
        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter>(), 
            new List<IInquiryAdapter>(), 
            new List<ISettlementAdapter>());


        // Act & Assert
        Assert.Throws<BillerNotSupportedException>(() => factory.GetPaymentAdapter(invalidCode!));
    }
}