using Moq;
using PayLink.BillerIntegration.Domain.Exceptions;
using PayLink.BillerIntegration.Infrastructure;
using PayLink.BillerIntegration.Infrastructure.Adapters;


namespace PayLink.UnitTests.BillerIntegration;

public class BillerFactoryTests
{
    [Fact]
    public void GetAdapter_WhenBillerIsElectroCo_ReturnsElectroCoAdapter()
    {
        // Arrange
        var mockElectro = new Mock<IBillerAdapter>();
        mockElectro.Setup(x => x.BillerCode).Returns("ELECTRO");
        
        var factory = new BillerAdapterFactory(new List<IBillerAdapter> { mockElectro.Object });


        // Act
        var result = factory.GetAdapter("ELECTRO");


        // Assert
        Assert.Equal(mockElectro.Object, result);
    }

    [Fact]
    public void GetAdapter_WhenBillerCodeIsLowercase_ReturnsElectroCoAdapter()
    {
        // Arrange
        var mockElectro = new Mock<IBillerAdapter>();
        mockElectro.Setup(x => x.BillerCode).Returns("ELECTRO");
        
        var factory = new BillerAdapterFactory(new List<IBillerAdapter> { mockElectro.Object });
        
        
        // Act
        var result = factory.GetAdapter("electro");


        // Assert
        Assert.Equal(mockElectro.Object, result);
    }

    [Fact]
    public void GetAdapter_WhenBillerCodeHasWhitespace_ReturnsAquaCoAdapter()
    {
        // Arrange
        var mockAqua = new Mock<IBillerAdapter>();
        mockAqua.Setup(x => x.BillerCode).Returns("AQUA");
        
        var factory = new BillerAdapterFactory(new List<IBillerAdapter> { mockAqua.Object });
        
        
        // Act
        var result = factory.GetAdapter("  AQUA  ");

        
        // Assert
        Assert.Equal(mockAqua.Object, result);
    }

    [Fact]
    public void GetAdapter_WhenBillerCodeIsUnknown_ThrowsBillerNotSupportedException()
    {
        // Arrange
        var mockElectro = new Mock<IBillerAdapter>();
        mockElectro.Setup(x => x.BillerCode).Returns("ELECTRO");
        
        var factory = new BillerAdapterFactory(new List<IBillerAdapter> { mockElectro.Object });


        // Act & Assert
        var exception = Assert.Throws<BillerNotSupportedException>(() => factory.GetAdapter("SharkCo"));
        Assert.Contains("SharkCo", exception.Message);
    }

    [Fact]
    public void GetAdapter_WhenAdapterListIsEmpty_ThrowsBillerNotSupportedException()
    {
        // Arrange
        var factory = new BillerAdapterFactory(new List<IBillerAdapter>());


        // Act & Assert
        Assert.Throws<BillerNotSupportedException>(() => factory.GetAdapter("ELECTRO"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void GetAdapter_WhenBillerCodeIsInvalid_ThrowsBillerNotSupportedException(string? invalidCode)
    {
        // Arrange
        var mockElectro = new Mock<IBillerAdapter>();
        mockElectro.Setup(x => x.BillerCode).Returns("ELECTRO");
        
        var factory = new BillerAdapterFactory(new List<IBillerAdapter> { mockElectro.Object });


        // Act & Assert
        Assert.Throws<BillerNotSupportedException>(() => factory.GetAdapter(invalidCode!));
    }
}