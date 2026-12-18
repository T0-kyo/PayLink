using System.Net;


namespace PayLink.Shared.Exceptions;

public class BaseException : Exception
{
    public HttpStatusCode StatusCode { get; set; }

    public BaseException(string message, HttpStatusCode statusCode) : base(message)
    {
        StatusCode = statusCode;
    }

    public BaseException(string message, HttpStatusCode statusCode, Exception? innerException) : base(message, innerException)
    {
        StatusCode = statusCode;
    }
}