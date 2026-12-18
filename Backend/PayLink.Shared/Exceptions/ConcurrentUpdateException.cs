using System.Net;


namespace PayLink.Shared.Exceptions;

/// <summary>
/// A transient write conflict (EF Core optimistic concurrency token) - another request changed the
/// same wallet/payment row first. It is not a server fault: the caller can retry immediately.
/// </summary>
public class ConcurrentUpdateException : BaseException
{
    public ConcurrentUpdateException(string message) : base(message, HttpStatusCode.Conflict) { }

    public ConcurrentUpdateException(string message, Exception innerException)
        : base(message, HttpStatusCode.Conflict, innerException) { }
}
