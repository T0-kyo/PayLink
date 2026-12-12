using PayLink.BillerIntegration.Infrastructure;
using PayLink.BillerIntegration.Infrastructure.Adapters;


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
}