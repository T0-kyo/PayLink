using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PayLink.BillerIntegration.Application;


namespace PayLink.BillerIntegration.Endpoints;

public static class CallbackEndpoints
{
    public static IEndpointRouteBuilder MapBillerIntegrationEndpoints(this IEndpointRouteBuilder app)
    {
        // Explicit anonymous exception (FR-14): external asynchronous webhook invoked by TopUpNet without a user JWT.
        // Deduplication is enforced by IdempotencyBehavior on ProcessBillerCallbackCommand.EventId.
        app.MapPost("/api/billers/callback", async (
            ProcessBillerCallbackCommand command,
            IMediator mediator,
            CancellationToken ct) =>
        {
            await mediator.Send(command, ct);

            return Results.Ok(new { status = "received" });
        })
        .AllowAnonymous()
        .WithName("BillerCallback")
        .WithSummary("FR-14: anonymous external webhook callback for asynchronous biller confirmations (e.g. TopUpNet).");

        return app;
    }
}