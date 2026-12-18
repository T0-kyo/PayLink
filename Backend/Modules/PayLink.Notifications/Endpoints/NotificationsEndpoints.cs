using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PayLink.Contracts.Security;
using PayLink.Notifications.Application.DevTools;
using PayLink.Notifications.Application.Queries;

namespace PayLink.Notifications.Endpoints;

public static class NotificationsEndpoints
{
    public static IEndpointRouteBuilder MapNotificationsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/notifications")
            .WithTags("Notifications");

        // Support view: what was sent (or not) for a payment / account.
        group.MapGet("/", async (
            Guid? paymentId,
            Guid? accountId,
            IMediator mediator,
            CancellationToken ct) =>
                Results.Ok(await mediator.Send(new GetNotificationsQuery(paymentId, accountId), ct)))
            .RequireAuthorization(PayLinkPolicies.Staff)
            .WithName("GetNotifications");

        // Dev-only switches to simulate an SMS / Email / Push outage (hard case 5 demos and manual testing).
        if (app.ServiceProvider.GetRequiredService<IHostEnvironment>().IsDevelopment())
        {
            var dev = group.MapGroup("/dev/fake-providers")
                .RequireAuthorization(PayLinkPolicies.AdminOnly);

            dev.MapGet("/", async (IMediator mediator, CancellationToken ct) =>
                Results.Ok(await mediator.Send(new GetFakeProvidersQuery(), ct)))
                .WithName("GetFakeProviders");

            dev.MapPut("/", async (
                [FromBody] SetFakeProvidersCommand command,
                IMediator mediator,
                CancellationToken ct) =>
                    Results.Ok(await mediator.Send(command, ct)))
                .WithName("SetFakeProviders");
        }

        return app;
    }
}
