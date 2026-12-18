using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PayLink.Audit.Application.Queries;
using PayLink.Contracts.Security;

namespace PayLink.Audit.Endpoints;

public static class AuditEndpoints
{
    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/audit")
            .WithTags("Audit")
            .RequireAuthorization(PayLinkPolicies.Staff);

        // Support / auditor view: what happened, to what, by whom and why. Read only by design.
        group.MapGet("/", async (
            string? action,
            string? entityType,
            Guid? entityId,
            Guid? actorAccountId,
            DateTime? from,
            DateTime? to,
            int? limit,
            IMediator mediator,
            CancellationToken ct) =>
                Results.Ok(await mediator.Send(
                    new GetAuditEntriesQuery(action, entityType, entityId, actorAccountId, from, to, limit),
                    ct)))
            .WithName("GetAuditEntries");

        return app;
    }
}
