using System.Net;
using PayLink.Shared.Exceptions;


namespace PayLink.BillerIntegration.Domain.Exceptions;

public class BillerSettlementFailedException : BaseException
{
    public BillerSettlementFailedException(string message) 
        : base(message, HttpStatusCode.BadGateway) // 502 Bad Gateway for a failed downstream fetch
    {
    }
}