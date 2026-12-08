using System.Net;


namespace PayLink.Shared.Exceptions;

public class ConflictException : BaseException
{
    public ConflictException(string message) : base(message, HttpStatusCode.Conflict) { }
}