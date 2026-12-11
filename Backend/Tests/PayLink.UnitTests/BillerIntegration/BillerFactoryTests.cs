using PayLink.BillerIntegration.Infrastructure;
using PayLink.BillerIntegration.Infrastructure.Adapters;


namespace PayLink.UnitTests.BillerIntegration;

public class BillerFactoryTests
{
    [Fact]
    public void GetAdapter_WhenBillerIsElectroCo_ReturnsElectroCoAdapter()
    {
        // Arrange
        // We manually create the list of adapters to pass to the factory.
        // We don't need Moq for this because the adapters have no dependencies yet.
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
}