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
        if (string.IsNullOrWhiteSpace(billerCode))
            throw new BillerNotSupportedException(billerCode ?? "NULL");

        var trimmedCode = billerCode.Trim();

        var adapter = _adapters.FirstOrDefault(a => 
            a.BillerCode.Equals(trimmedCode, StringComparison.OrdinalIgnoreCase));
        
        if (adapter == null)
            throw new BillerNotSupportedException(billerCode);

        return adapter;
    }
}