using System.Net;
using PayLink.Shared.Exceptions;


namespace PayLink.BillerIntegration.Domain.Exceptions;

public class BillerInquiryFailedException : BaseException
{
    public BillerInquiryFailedException(string message) 
        : base(message, HttpStatusCode.BadRequest) 
    {
    }
}