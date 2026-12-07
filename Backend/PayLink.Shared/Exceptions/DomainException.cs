using System.Net;


namespace PayLink.Shared.Exceptions;

public class DomainException : BaseException
{
    public DomainException(string message) : base(message, HttpStatusCode.BadRequest)
    {
    }
}