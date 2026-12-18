using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using PayLink.Contracts.Security;
using PayLink.PaymentProcessing.Application;
using PayLink.Shared.Exceptions;

namespace PayLink.PaymentProcessing.Endpoints;

public record CreatePaymentRequest(
    string BillerCode,
    string CustomerReference,
    decimal Amount);

public record SubmitRefundRequest(string Reason);
public record ReviewRefundRequest(bool Approved, string? Notes);

public static class PaymentEndpoints
{
    private const string IdempotencyHeader = "Idempotency-Key";

    public static IEndpointRouteBuilder MapPaymentProcessingEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/payments/inquiry", async (
            string billerCode,
            string customerReference,
            ICurrentUser currentUser,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var accountId = RequireAccountId(currentUser);
            var inquiry = await mediator.Send(new InquireBillQuery(billerCode, customerReference, accountId), ct);
            return Results.Ok(inquiry);
        })
        .RequireAuthorization(PayLinkPolicies.Authenticated)
        .WithName("InquireBill")
        .WithSummary("FR-8: query a live biller for the amount due and preview the service fee and total.");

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

            var payment = await mediator.Send(command, ct);

            return Results.Ok(new
            {
                payment.Id,
                payment.AccountId,
                payment.BillerCode,
                payment.CustomerReference,
                Amount = payment.Amount.Amount,
                Fee = payment.Fee.Amount,
                Total = payment.Amount.Amount + payment.Fee.Amount,
                payment.BillerReference,
                Status = payment.Status.ToString(),
                payment.FailureReason
            });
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

        return app;
    }

    private static Guid RequireAccountId(ICurrentUser currentUser)
    {
        if (!currentUser.IsAuthenticated || currentUser.AccountId is not { } accountId)
            throw new UnauthorizedException("Authentication is required.");

        return accountId;
    }
}