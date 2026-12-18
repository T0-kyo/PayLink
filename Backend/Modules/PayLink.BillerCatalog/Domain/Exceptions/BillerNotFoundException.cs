using System.Net;
using PayLink.Shared.Exceptions;


namespace PayLink.BillerCatalog.Domain.Exceptions;

public class BillerNotFoundException : BaseException
{
    public BillerNotFoundException(Guid id)
        : base($"Biller '{id}' was not found.", HttpStatusCode.NotFound)
    {
    }

    public BillerNotFoundException(string code)
        : base($"Biller with code '{code}' was not found.", HttpStatusCode.NotFound)
    {
    }
}