using PayLink.BillerIntegration.Domain.Exceptions;
using PayLink.BillerIntegration.Infrastructure.Adapters;

namespace PayLink.BillerIntegration.Infrastructure;

public class BillerAdapterFactory
{
    private readonly IEnumerable<IBillerAdapter> _paymentAdapters;
    private readonly IEnumerable<IInquiryAdapter> _inquiryAdapters;
    private readonly IEnumerable<ISettlementAdapter> _settlementAdapters;

    public BillerAdapterFactory(
        IEnumerable<IBillerAdapter> paymentAdapters,
        IEnumerable<IInquiryAdapter> inquiryAdapters,
        IEnumerable<ISettlementAdapter> settlementAdapters)
    {
        _paymentAdapters = paymentAdapters;
        _inquiryAdapters = inquiryAdapters;
        _settlementAdapters = settlementAdapters;
    }

    public IBillerAdapter GetPaymentAdapter(string billerCode)
    {
        if (string.IsNullOrWhiteSpace(billerCode))
            throw new BillerNotSupportedException(billerCode ?? "NULL");

        var trimmedCode = billerCode.Trim();
        var adapter = _paymentAdapters.FirstOrDefault(a => 
            a.BillerCode.Equals(trimmedCode, StringComparison.OrdinalIgnoreCase));
        
        if (adapter == null)
            throw new BillerNotSupportedException(billerCode);

        return adapter;
    }

    public IInquiryAdapter GetInquiryAdapter(string billerCode)
    {
        if (string.IsNullOrWhiteSpace(billerCode))
            throw new BillerNotSupportedException(billerCode ?? "NULL");

        var trimmedCode = billerCode.Trim();
        var adapter = _inquiryAdapters.FirstOrDefault(a => 
            a.BillerCode.Equals(trimmedCode, StringComparison.OrdinalIgnoreCase));
        
        if (adapter == null)
            throw new BillerNotSupportedException($"{billerCode} does not support live inquiry.");

        return adapter;
    }

    public ISettlementAdapter GetSettlementAdapter(string billerCode)
    {
        if (string.IsNullOrWhiteSpace(billerCode))
            throw new BillerNotSupportedException(billerCode ?? "NULL");

        var trimmedCode = billerCode.Trim();
        var adapter = _settlementAdapters.FirstOrDefault(a => 
            a.BillerCode.Equals(trimmedCode, StringComparison.OrdinalIgnoreCase));
        
        if (adapter == null)
            throw new BillerNotSupportedException($"{billerCode} does not support settlement files.");

        return adapter;
    }
}