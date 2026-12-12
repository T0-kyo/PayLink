using System.Net;
using PayLink.Shared.Exceptions;

namespace PayLink.BillerIntegration.Domain.Exceptions;

public class BillerNotSupportedException : BaseException
{
    public BillerNotSupportedException(string billerCode) 
        : base($"Biller code '{billerCode}' is not supported or configured.", HttpStatusCode.BadRequest) 
    {
    }
}