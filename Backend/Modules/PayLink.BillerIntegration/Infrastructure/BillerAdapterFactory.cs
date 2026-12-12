using PayLink.BillerIntegration.Domain.Exceptions;
using PayLink.BillerIntegration.Infrastructure.Adapters;


namespace PayLink.BillerIntegration.Infrastructure;

public class BillerAdapterFactory
{
    private readonly IEnumerable<IBillerAdapter> _adapters;

    public BillerAdapterFactory(IEnumerable<IBillerAdapter> adapters)
    {
        _adapters = adapters;
    }

    public IBillerAdapter GetAdapter(string billerCode)
    {
        return null!;
    }
}