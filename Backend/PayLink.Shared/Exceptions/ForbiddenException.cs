using System.Net;

namespace PayLink.Shared.Exceptions;

public class ForbiddenException : BaseException
{
    public ForbiddenException(string message) : base(message, HttpStatusCode.Forbidden)
    {
    }
}
