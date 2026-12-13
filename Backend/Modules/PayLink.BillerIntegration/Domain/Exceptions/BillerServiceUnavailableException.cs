using System.Net;
using PayLink.Shared.Exceptions;


namespace PayLink.BillerIntegration.Domain.Exceptions;

public class BillerServiceUnavailableException : BaseException
{
    public BillerServiceUnavailableException(string billerName) 
        : base($"The service for {billerName} is currently unavailable.", HttpStatusCode.ServiceUnavailable) 
    {
    }
}