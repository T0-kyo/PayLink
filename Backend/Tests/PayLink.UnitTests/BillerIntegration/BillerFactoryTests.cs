using PayLink.BillerIntegration.Infrastructure;
using PayLink.BillerIntegration.Infrastructure.Adapters;
using PayLink.BillerIntegration.Domain.Exceptions;


namespace PayLink.UnitTests.BillerIntegration;

public class BillerFactoryTests
{
    [Fact]
    public void GetAdapter_WhenBillerIsElectroCo_ReturnsElectroCoAdapter()
    {
        // Arrange
        var adapters = new List<IBillerAdapter>
        {
            new ElectroCoAdapter(),
            new AquaCoAdapter(),
            new TopUpNetAdapter(),
            new NetCoAdapter()
        };

        var factory = new BillerAdapterFactory(adapters);
        

        // Act
        var result = factory.GetAdapter("ELECTRO");
        

        // Assert
        Assert.IsType<ElectroCoAdapter>(result);
    }

    [Fact]
    public void GetAdapter_WhenBillerCodeIsLowercase_ReturnsElectroCoAdapter()
    {
        // Arrange
        var adapters = new List<IBillerAdapter>
        {
            new ElectroCoAdapter(),
            new AquaCoAdapter(),
            new TopUpNetAdapter(),
            new NetCoAdapter()
        };
        
        var factory = new BillerAdapterFactory(adapters);


        // Act
        var result = factory.GetAdapter("electro");


        // Assert
        Assert.IsType<ElectroCoAdapter>(result);
    }

    [Fact]
    public void GetAdapter_WhenBillerCodeHasWhitespace_ReturnsAquaCoAdapter()
    {
        // Arrange
        var adapters = new List<IBillerAdapter>
        {
            new ElectroCoAdapter(),
            new AquaCoAdapter(),
            new TopUpNetAdapter(),
            new NetCoAdapter()
        };
        
        var factory = new BillerAdapterFactory(adapters);


        // Act
        var result = factory.GetAdapter("  AQUA  ");


        // Assert
        Assert.IsType<AquaCoAdapter>(result);
    }

    [Fact]
    public void GetAdapter_WhenBillerCodeIsUnknown_ThrowsBillerNotSupportedException()
    {
        // Arrange
        var adapters = new List<IBillerAdapter>
        {
            new ElectroCoAdapter(),
            new AquaCoAdapter()
        };
        
        var factory = new BillerAdapterFactory(adapters);


        // Act & Assert
        var exception = Assert.Throws<BillerNotSupportedException>(() => factory.GetAdapter("UNKNOWN"));


        // Optional: We can also assert that the error message contains the bad biller code
        Assert.Contains("UNKNOWN", exception.Message);
    }

    [Fact]
    public void GetAdapter_WhenAdapterListIsEmpty_ThrowsBillerNotSupportedException()
    {
        // Arrange
        var emptyAdapters = new List<IBillerAdapter>(); // Empty list
        var factory = new BillerAdapterFactory(emptyAdapters);


        // Act & Assert
        Assert.Throws<BillerNotSupportedException>(() => factory.GetAdapter("ELECTRO"));
    }

    [Fact]
    public void GetAdapter_WhenBillerCodeIsNullOrEmpty_ThrowsBillerNotSupportedException()
    {
        // Arrange
        var adapters = new List<IBillerAdapter> { new ElectroCoAdapter() };
        var factory = new BillerAdapterFactory(adapters);

        // Act & Assert
        Assert.Throws<BillerNotSupportedException>(() => factory.GetAdapter(null!));
        Assert.Throws<BillerNotSupportedException>(() => factory.GetAdapter(""));
        Assert.Throws<BillerNotSupportedException>(() => factory.GetAdapter("   "));
    }
}