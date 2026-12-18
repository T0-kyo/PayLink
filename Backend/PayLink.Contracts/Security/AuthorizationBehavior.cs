using MediatR;

namespace PayLink.Contracts.Security;

/// <summary>
/// MediatR pipeline behavior that enforces every registered <see cref="IRequestAuthorizer{TRequest}"/>
/// before passing the request down to the handler (or idempotency / persistence behaviors).
/// Requests with no authorizer (e.g., anonymous login or internal system commands) pass straight through.
/// </summary>
public sealed class AuthorizationBehavior<TRequest, TResponse>(
    IEnumerable<IRequestAuthorizer<TRequest>> authorizers,
    ICurrentUser currentUser) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        foreach (var authorizer in authorizers)
        {
            await authorizer.AuthorizeAsync(request, currentUser, cancellationToken);
        }

        return await next();
    }
}
