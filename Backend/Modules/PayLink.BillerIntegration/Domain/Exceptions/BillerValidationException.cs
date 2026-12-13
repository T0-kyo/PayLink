using System.Net;
using PayLink.Shared.Exceptions;


namespace PayLink.BillerIntegration.Domain.Exceptions;

public class BillerValidationException : BaseException
{
    public BillerValidationException(string message) 
        : base(message, HttpStatusCode.BadRequest) 
    {
    }
}