namespace PayLink.Api.Modules.PaymentProcessing.Domain.Fraud;

public interface IFraudCheckHandler
{
    IFraudCheckHandler SetNext(IFraudCheckHandler next);
    FraudCheckResult Handle(FraudCheckContext context);
}

public abstract class FraudCheckHandlerBase : IFraudCheckHandler
{
    private IFraudCheckHandler? _next;

    public IFraudCheckHandler SetNext(IFraudCheckHandler next)
    {
        _next = next;
        return next;
    }

    public FraudCheckResult Handle(FraudCheckContext context)
    {
        var result = Check(context);
        if (!result.IsAllowed)
            return result;

        return _next?.Handle(context) ?? FraudCheckResult.Allow();
    }

    protected abstract FraudCheckResult Check(FraudCheckContext context);
}