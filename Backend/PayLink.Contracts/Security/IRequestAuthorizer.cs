namespace PayLink.Contracts.Security;

/// <summary>
/// Request-level authorization rule executed by <see cref="AuthorizationBehavior{TRequest, TResponse}"/>
/// inside the MediatR pipeline before the handler runs.
/// </summary>
public interface IRequestAuthorizer<in TRequest>
{
    Task AuthorizeAsync(TRequest request, ICurrentUser currentUser, CancellationToken ct);
}
