using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using PayLink.BillerCatalog.Application.Commands;
using PayLink.BillerCatalog.Application.Queries;
using PayLink.Contracts.Billers;
using PayLink.Shared.ValueObjects;


namespace PayLink.BillerCatalog.Endpoints;

public record CreateBillerRequest(
    string Code,
    string Name,
    decimal MinAmount,
    decimal MaxAmount,
    IReadOnlyList<RequiredFieldInfo> RequiredFields,
    bool SupportsInquiry,
    bool SupportsReconciliation,
    string? ApiVersion = null);

public record UpdateBillerRequest(
    string Name,
    decimal MinAmount,
    decimal MaxAmount,
    IReadOnlyList<RequiredFieldInfo> RequiredFields,
    bool SupportsInquiry,
    bool SupportsReconciliation,
    string? ApiVersion = null);

public record BillerResponse(
    Guid Id,
    string Code,
    string Name,
    string ApiVersion,
    decimal MinAmount,
    decimal MaxAmount,
    IReadOnlyList<RequiredFieldInfo> RequiredFields,
    bool SupportsInquiry,
    bool SupportsReconciliation,
    bool Active)
{
    public static BillerResponse From(BillerInfo info) => new(
        info.Id,
        info.Code,
        info.Name,
        info.ApiVersion,
        info.MinAmount.Amount,
        info.MaxAmount.Amount,
        info.RequiredFields,
        info.SupportsInquiry,
        info.SupportsReconciliation,
        info.Active);
}

public static class BillerCatalogEndpoints
{
    public static IEndpointRouteBuilder MapBillerCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        var publicGroup = app.MapGroup("/api/billers").WithTags("Billers");

        publicGroup.MapGet("/", async (IMediator mediator, CancellationToken ct) =>
        {
            var billers = await mediator.Send(new GetActiveBillersQuery(), ct);
            return Results.Ok(billers.Select(BillerResponse.From).ToList());
        })
        .WithName("GetActiveBillers");

        var adminGroup = app.MapGroup("/api/admin/billers").WithTags("Admin - Billers");

        adminGroup.MapGet("/", async (IMediator mediator, CancellationToken ct) =>
        {
            var billers = await mediator.Send(new GetAllBillersQuery(), ct);
            return Results.Ok(billers.Select(BillerResponse.From).ToList());
        })
        .WithName("GetAllBillersAdmin");

        adminGroup.MapPost("/", async (
            [FromBody] CreateBillerRequest request,
            [FromHeader(Name = "X-Actor-Account-Id")] Guid? actorAccountId,
            [FromHeader(Name = "X-Actor-Reason")] string? actorReason,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var command = new CreateBillerCommand(
                request.Code,
                request.Name,
                new Money(request.MinAmount),
                new Money(request.MaxAmount),
                SerializeFields(request.RequiredFields),
                request.SupportsInquiry,
                request.SupportsReconciliation,
                request.ApiVersion ?? "v1",
                ActorReason: actorReason,
                ActorAccountId: actorAccountId);

            var created = await mediator.Send(command, ct);

            return Results.Created($"/api/admin/billers/{created.Id}", BillerResponse.From(created));
        })
        .WithName("CreateBiller");

        adminGroup.MapPut("/{id:guid}", async (
            Guid id,
            [FromBody] UpdateBillerRequest request,
            [FromHeader(Name = "X-Actor-Account-Id")] Guid? actorAccountId,
            [FromHeader(Name = "X-Actor-Reason")] string? actorReason,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var command = new UpdateBillerCommand(
                id,
                request.Name,
                new Money(request.MinAmount),
                new Money(request.MaxAmount),
                SerializeFields(request.RequiredFields),
                request.SupportsInquiry,
                request.SupportsReconciliation,
                request.ApiVersion ?? "v1",
                ActorReason: actorReason,
                ActorAccountId: actorAccountId);

            var updated = await mediator.Send(command, ct);

            return Results.Ok(BillerResponse.From(updated));
        })
        .WithName("UpdateBiller");

        adminGroup.MapPatch("/{id:guid}/activate", async (
            Guid id,
            [FromHeader(Name = "X-Actor-Account-Id")] Guid? actorAccountId,
            [FromHeader(Name = "X-Actor-Reason")] string? actorReason,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var activated = await mediator.Send(new ActivateBillerCommand(id, actorReason, actorAccountId), ct);
            return Results.Ok(BillerResponse.From(activated));
        })
        .WithName("ActivateBiller");

        adminGroup.MapPatch("/{id:guid}/deactivate", async (
            Guid id,
            [FromHeader(Name = "X-Actor-Account-Id")] Guid? actorAccountId,
            [FromHeader(Name = "X-Actor-Reason")] string? actorReason,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var deactivated = await mediator.Send(new DeactivateBillerCommand(id, actorReason, actorAccountId), ct);
            return Results.Ok(BillerResponse.From(deactivated));
        })
        .WithName("DeactivateBiller");

        return app;
    }

    private static string SerializeFields(IReadOnlyList<RequiredFieldInfo>? fields)
        => JsonSerializer.Serialize(fields ?? []);
}