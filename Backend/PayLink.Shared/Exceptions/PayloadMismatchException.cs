using System.Net;


namespace PayLink.Shared.Exceptions;

public class PayloadMismatchException : BaseException
{
    public PayloadMismatchException(string message) : base(message, HttpStatusCode.UnprocessableEntity) { }
}