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
        app.MapPost("/api/billers/callback", async (
            ProcessBillerCallbackCommand command,
            IMediator mediator,
            CancellationToken ct) =>
        {
            await mediator.Send(command, ct);

            return Results.Ok(new { status = "received" });
        })
        .WithName("BillerCallback");

        return app;
    }
}