using System.Net;


namespace PayLink.Shared.Exceptions;

public class PayloadMismatchException : BaseException
{
    // Decisions log #9: reusing an idempotency key with a modified payload is 409 Conflict.
    public PayloadMismatchException(string message) : base(message, HttpStatusCode.Conflict) { }
}