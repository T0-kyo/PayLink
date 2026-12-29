using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using PayLink.Contracts.Audit;
using PayLink.Contracts.Data;
using PayLink.Contracts.Security;
using PayLink.PaymentProcessing.Application;
using PayLink.PaymentProcessing.Configurations;
using PayLink.Shared.Exceptions;

namespace PayLink.PaymentProcessing.Endpoints;

public record CreatePaymentRequest(
    string BillerCode,
    string CustomerReference,
    decimal Amount);

public record SubmitRefundRequest(string Reason);

public record InquireBillRequest(
    string BillerCode,
    string CustomerReference);

public record ReviewRefundRequest(bool Approved, string? Notes);

public record UpdateFraudLimitsRequest(
    int MaxPaymentsPerMinute,
    decimal BasicDailyLimit,
    decimal VerifiedDailyLimit);

public static class PaymentEndpoints
{
    private const string IdempotencyHeader = "Idempotency-Key";

    public static IEndpointRouteBuilder MapPaymentProcessingEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/payments/inquiry", async (
            [FromBody] InquireBillRequest request,
            ICurrentUser currentUser,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var accountId = RequireAccountId(currentUser);

            var result = await mediator.Send(
                new InquireBillQuery(accountId, request.BillerCode, request.CustomerReference),
                ct);

            return Results.Ok(new
            {
                billAmount = result.BillAmount.Amount,
                fee = result.Fee.Amount,
                total = result.Total.Amount
            });
        })
        .WithName("InquireBill")
        .WithSummary("FR-8: live bill inquiry with PayLink service fee preview for the authenticated caller.")
        .RequireAuthorization(PayLinkPolicies.Authenticated);

        app.MapPost("/api/payments", async (
            [FromHeader(Name = IdempotencyHeader)] string? idempotencyKey,
            [FromBody] CreatePaymentRequest request,
            ICurrentUser currentUser,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var accountId = RequireAccountId(currentUser);

            if (string.IsNullOrWhiteSpace(idempotencyKey))
                throw new DomainException($"The '{IdempotencyHeader}' header is required.");
            if (idempotencyKey.Length > 59)
                throw new DomainException($"The '{IdempotencyHeader}' header must be at most 59 characters.");

            // Decision #9: scope idempotency key per payer account.
            var scopedKey = $"payment:{accountId:N}:{idempotencyKey.Trim()}";

            var command = new ProcessPaymentCommand(
                IdempotencyKey: scopedKey,
                AccountId: accountId,
                BillerCode: request.BillerCode,
                CustomerReference: request.CustomerReference,
                Amount: request.Amount);

            var result = await mediator.Send(command, ct);

            return Results.Ok(result);
        })
        .RequireAuthorization(PayLinkPolicies.Authenticated)
        .WithName("ProcessPayment")
        .WithSummary("FR-9/FR-10: pay a bill from the caller's own wallet (identity, role, verification, and blocked status derived server-side).");

        app.MapPost("/api/payments/{paymentId:guid}/refund", async (
            Guid paymentId,
            [FromBody] SubmitRefundRequest request,
            ICurrentUser currentUser,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var accountId = RequireAccountId(currentUser);

            var refund = await mediator.Send(
                new RequestRefundCommand(paymentId, accountId, request.Reason),
                ct);

            return Results.Created($"/api/refunds/{refund.Id}", new
            {
                refund.Id,
                refund.PaymentId,
                refund.AccountId,
                Amount = refund.Amount.Amount,
                refund.Reason,
                Status = refund.Status.ToString()
            });
        })
        .RequireAuthorization(PayLinkPolicies.Authenticated)
        .WithName("RequestRefund")
        .WithSummary("FR-27: request a refund for a completed payment owned by the caller.");

        app.MapPost("/api/refunds/{refundId:guid}/review", async (
            Guid refundId,
            [FromBody] ReviewRefundRequest request,
            ICurrentUser currentUser,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var actorAccountId = RequireAccountId(currentUser);

            var refund = await mediator.Send(
                new ReviewRefundCommand(refundId, request.Approved, request.Notes, actorAccountId),
                ct);

            return Results.Ok(new
            {
                refund.Id,
                refund.PaymentId,
                Status = refund.Status.ToString(),
                refund.ReviewerNotes,
                refund.ReviewedAt
            });
        })
        .RequireAuthorization(PayLinkPolicies.Staff)
        .WithName("ReviewRefund")
        .WithSummary("FR-27: Support/Admin approves or rejects a refund request.");

        app.MapGet("/api/payments/{reference}", async (
            string reference,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(new GetPaymentByReferenceQuery(reference), ct);
            return Results.Ok(result);
        })
        .RequireAuthorization(PayLinkPolicies.Staff)
        .WithName("GetPaymentByReference")
        .WithSummary("FR-20: Support/Admin lookup of a payment by payment ID or biller reference, with refund history and audit link.");

        app.MapGet("/api/admin/limits", (FraudSettingsStore store) => Results.Ok(store.Current))
            .RequireAuthorization(PayLinkPolicies.AdminOnly)
            .WithName("GetFraudLimits")
            .WithSummary("FR-24: read current runtime fraud and daily payment limits.");

        app.MapPut("/api/admin/limits", async (
            [FromBody] UpdateFraudLimitsRequest request,
            FraudSettingsStore store,
            ICurrentUser currentUser,
            IAuditLogger audit,
            IApplicationDbContext db,
            CancellationToken ct) =>
        {
            var actorAccountId = RequireAccountId(currentUser);
            var previous = store.Current;
            var updated = store.Update(
                request.MaxPaymentsPerMinute,
                request.BasicDailyLimit,
                request.VerifiedDailyLimit);

            audit.Record(new AuditRecord(
                AuditActions.FraudLimitsUpdated,
                AuditEntityTypes.FraudSettings,
                null,
                "Fraud and daily limits updated at runtime.",
                actorAccountId,
                currentUser.Role ?? AuditActorKinds.Admin,
                JsonSerializer.Serialize(new { previous, updated })));

            await db.SaveChangesAsync(ct);

            return Results.Ok(updated);
        })
        .RequireAuthorization(PayLinkPolicies.AdminOnly)
        .WithName("UpdateFraudLimits")
        .WithSummary("FR-24: Admin updates velocity and daily payment limits at runtime without redeploying.");

        return app;
    }

    private static Guid RequireAccountId(ICurrentUser currentUser)
    {
        if (!currentUser.IsAuthenticated || currentUser.AccountId is not { } accountId)
            throw new UnauthorizedException("Authentication is required.");

        return accountId;
    }
}