using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PayLink.FeesCommissions.Application.Commands.CreateFeeRule;
using PayLink.FeesCommissions.Application.Commands.UpdateFeeRule;
using PayLink.Contracts.Security;
using PayLink.FeesCommissions.Application.DTOs;
using PayLink.FeesCommissions.Application.Queries.CalculateFee;
using PayLink.FeesCommissions.Application.Queries.GetCommissions;
using PayLink.FeesCommissions.Application.Queries.GetFeeRules;

namespace PayLink.FeesCommissions.Endpoints;

/// <summary>
/// Thin routes only: map HTTP → Command/Query → <c>ISender.Send</c>. No business logic, no try/catch.
/// AUTHORIZATION: role policies per route (registered once in the Host); the "agents see only their own" rule
/// needs the caller's id and is enforced in the handler through <c>CommissionAccessPolicy</c>.
/// </summary>
public static class FeesCommissionsEndpoints
{
    public static IEndpointRouteBuilder MapFeesCommissionsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/fees-commissions").WithTags("Fees & Commissions");

        group.MapGet("/fee-rules", async (Guid? billerId, bool? includeInactive, ISender sender, CancellationToken ct) =>
                Results.Ok(await sender.Send(new GetFeeRulesQuery(billerId, includeInactive ?? false), ct)))
            .RequireAuthorization(PayLinkPolicies.Staff)
            .WithSummary("Support/Admin: list fee rules (optionally for one biller).");

        group.MapPost("/fee-rules", async (CreateFeeRuleRequest body, ISender sender, CancellationToken ct) =>
            {
                var id = await sender.Send(new CreateFeeRuleCommand(body.BillerId, body.ServiceId, body.Rule, body.BillerCode), ct);
                return Results.Created($"/api/fees-commissions/fee-rules/{id}", new { id });
            })
            .RequireAuthorization(PayLinkPolicies.AdminOnly)
            .WithSummary("Admin: create a fee rule (fixed, percentage, tiered or promotional).");

        group.MapPut("/fee-rules/{feeRuleId:guid}",
                async (Guid feeRuleId, UpdateFeeRuleRequest body, ISender sender, CancellationToken ct) =>
                {
                    await sender.Send(new UpdateFeeRuleCommand(feeRuleId, body.Rule, body.IsActive, body.BillerCode), ct);
                    return Results.NoContent();
                })
            .RequireAuthorization(PayLinkPolicies.AdminOnly)
            .WithSummary("FR-24: Admin edits fee values or (de)activates a rule without a redeploy.");

        group.MapGet("/calculate",
                async (string? billerCode, Guid? billerId, Guid? serviceId, decimal amount, ISender sender, CancellationToken ct) =>
                    Results.Ok(await sender.Send(new CalculateFeeQuery(billerCode, billerId, serviceId, amount), ct)))
            .RequireAuthorization(PayLinkPolicies.Authenticated)
            .WithSummary("FR-8: preview service fee and total amount for a bill payment.");

        group.MapGet("/commissions",
                async (Guid? agentId, DateTime? from, DateTime? to, int? page, int? pageSize, ISender sender, CancellationToken ct) =>
                    Results.Ok(await sender.Send(new GetCommissionsQuery(agentId, from, to, page, pageSize), ct)))
            .RequireAuthorization(PayLinkPolicies.Authenticated) // scoped in the handler: agents see only their own
            .WithSummary("Commissions, newest first. Agents see their own; Support/Admin can filter by agent.");

        return app;
    }

    public sealed record CreateFeeRuleRequest(Guid BillerId, Guid? ServiceId, FeeRuleInputDto Rule, string? BillerCode = null);

    public sealed record UpdateFeeRuleRequest(FeeRuleInputDto Rule, bool IsActive, string? BillerCode = null);
}
