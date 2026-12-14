using Moq;
using PayLink.BillerIntegration.Domain.Exceptions;
using PayLink.BillerIntegration.Infrastructure;
using PayLink.BillerIntegration.Infrastructure.Adapters;


namespace PayLink.UnitTests.BillerIntegration;

public class BillerFactoryTests
{
    // ==========================================
    // 1. PAYMENT ADAPTER TESTS (5 Tests)
    // ==========================================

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

    [Theory]
    [InlineData("electro")]
    [InlineData("Electro")]
    [InlineData("eLeCtRo")]
    public void GetPaymentAdapter_WhenBillerCodeHasDifferentCasing_ReturnsAdapter(string billerCode)
    {
        // Arrange
        var mockElectro = new Mock<IBillerAdapter>();
        mockElectro.Setup(x => x.BillerCode).Returns("ELECTRO");

        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter> { mockElectro.Object }, 
            new List<IInquiryAdapter>(), 
            new List<ISettlementAdapter>());

        // Act
        var result = factory.GetPaymentAdapter(billerCode);

        // Assert
        Assert.Equal(mockElectro.Object, result);
    }

    [Fact]
    public void GetPaymentAdapter_WhenBillerCodeHasWhitespace_ReturnsAdapter()
    {
        // Arrange
        var mockElectro = new Mock<IBillerAdapter>();
        mockElectro.Setup(x => x.BillerCode).Returns("ELECTRO");

        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter> { mockElectro.Object }, 
            new List<IInquiryAdapter>(), 
            new List<ISettlementAdapter>());

        // Act
        var result = factory.GetPaymentAdapter("  ELECTRO  ");

        // Assert
        Assert.Equal(mockElectro.Object, result);
    }

    [Fact]
    public void GetPaymentAdapter_WhenBillerIsNotSupported_ThrowsException()
    {
        // Arrange
        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter>(), 
            new List<IInquiryAdapter>(), 
            new List<ISettlementAdapter>());

        // Act & Assert
        Assert.Throws<BillerNotSupportedException>(() => factory.GetPaymentAdapter("UNKNOWN"));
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

    // ==========================================
    // 2. INQUIRY ADAPTER TESTS (5 Tests)
    // ==========================================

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

    [Theory]
    [InlineData("aqua")]
    [InlineData("Aqua")]
    [InlineData("aQuA")]
    public void GetInquiryAdapter_WhenBillerCodeHasDifferentCasing_ReturnsAdapter(string billerCode)
    {
        // Arrange
        var mockAqua = new Mock<IInquiryAdapter>();
        mockAqua.Setup(x => x.BillerCode).Returns("AQUA");

        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter>(), 
            new List<IInquiryAdapter> { mockAqua.Object }, 
            new List<ISettlementAdapter>());

        // Act
        var result = factory.GetInquiryAdapter(billerCode);

        // Assert
        Assert.Equal(mockAqua.Object, result);
    }

    [Fact]
    public void GetInquiryAdapter_WhenBillerCodeHasWhitespace_ReturnsAdapter()
    {
        // Arrange
        var mockAqua = new Mock<IInquiryAdapter>();
        mockAqua.Setup(x => x.BillerCode).Returns("AQUA");

        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter>(), 
            new List<IInquiryAdapter> { mockAqua.Object }, 
            new List<ISettlementAdapter>());

        // Act
        var result = factory.GetInquiryAdapter("  AQUA  ");

        // Assert
        Assert.Equal(mockAqua.Object, result);
    }

    [Fact]
    public void GetInquiryAdapter_WhenBillerDoesNotSupportInquiry_ThrowsException()
    {
        // Arrange
        // Empty inquiry list simulates a biller like TopUpNet
        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter>(), 
            new List<IInquiryAdapter>(), 
            new List<ISettlementAdapter>());

        // Act & Assert
        Assert.Throws<BillerNotSupportedException>(() => factory.GetInquiryAdapter("TOPUP"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void GetInquiryAdapter_WhenBillerCodeIsInvalid_ThrowsException(string? invalidCode)
    {
        // Arrange
        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter>(), 
            new List<IInquiryAdapter>(), 
            new List<ISettlementAdapter>());

        // Act & Assert
        Assert.Throws<BillerNotSupportedException>(() => factory.GetInquiryAdapter(invalidCode!));
    }

    // ==========================================
    // 3. SETTLEMENT ADAPTER TESTS (5 Tests)
    // ==========================================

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

    [Theory]
    [InlineData("electro")]
    [InlineData("Electro")]
    [InlineData("eLeCtRo")]
    public void GetSettlementAdapter_WhenBillerCodeHasDifferentCasing_ReturnsAdapter(string billerCode)
    {
        // Arrange
        var mockElectro = new Mock<ISettlementAdapter>();
        mockElectro.Setup(x => x.BillerCode).Returns("ELECTRO");

        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter>(), 
            new List<IInquiryAdapter>(), 
            new List<ISettlementAdapter> { mockElectro.Object });

        // Act
        var result = factory.GetSettlementAdapter(billerCode);

        // Assert
        Assert.Equal(mockElectro.Object, result);
    }

    [Fact]
    public void GetSettlementAdapter_WhenBillerCodeHasWhitespace_ReturnsAdapter()
    {
        // Arrange
        var mockElectro = new Mock<ISettlementAdapter>();
        mockElectro.Setup(x => x.BillerCode).Returns("ELECTRO");

        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter>(), 
            new List<IInquiryAdapter>(), 
            new List<ISettlementAdapter> { mockElectro.Object });

        // Act
        var result = factory.GetSettlementAdapter("  ELECTRO  ");

        // Assert
        Assert.Equal(mockElectro.Object, result);
    }

    [Fact]
    public void GetSettlementAdapter_WhenBillerDoesNotSupportSettlement_ThrowsException()
    {
        // Arrange
        // Empty settlement list simulates a biller like AquaCo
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
    public void GetSettlementAdapter_WhenBillerCodeIsInvalid_ThrowsException(string? invalidCode)
    {
        // Arrange
        var factory = new BillerAdapterFactory(
            new List<IBillerAdapter>(), 
            new List<IInquiryAdapter>(), 
            new List<ISettlementAdapter>());

        // Act & Assert
        Assert.Throws<BillerNotSupportedException>(() => factory.GetSettlementAdapter(invalidCode!));
    }
}