using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PayLink.Contracts.Security;
using PayLink.Reconciliation.Application;
using PayLink.Reconciliation.Application.Queries;

namespace PayLink.Reconciliation.Endpoints;

public static class ReconciliationEndpoints
{
    public static IEndpointRouteBuilder MapReconciliationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/reconciliation")
            .WithTags("Reconciliation")
            .RequireAuthorization(PayLinkPolicies.Staff);

        // Manual run for one biller and business day (support, demos, and the hard-case tests).
        group.MapPost("/run", async (
            string billerCode,
            DateOnly? date,
            bool? force,
            IMediator mediator,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(billerCode))
                return Results.BadRequest(new { error = "billerCode is required." });

            var result = await mediator.Send(
                new RunReconciliationCommand(billerCode, date, force ?? false), ct);

            return Results.Ok(result);
        })
        .WithName("RunReconciliation");

        // The difference report for one biller and business day.
        group.MapGet("/reports", async (
            string billerCode,
            DateOnly date,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var report = await mediator.Send(new GetReconciliationReportQuery(billerCode, date), ct);

            return report is null ? Results.NotFound() : Results.Ok(report);
        })
        .WithName("GetReconciliationReport");

        // Only the rows support has to review.
        group.MapGet("/discrepancies", async (
            string billerCode,
            DateOnly date,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var report = await mediator.Send(new GetReconciliationReportQuery(billerCode, date), ct);

            return report is null
                ? Results.NotFound()
                : Results.Ok(report.Items.Where(i => i.IsDiscrepancy).ToList());
        })
        .WithName("GetReconciliationDiscrepancies");

        return app;
    }
}
