using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using PayLink.PaymentProcessing.Application;

namespace PayLink.PaymentProcessing.Endpoints;

public record CreatePaymentRequest(
    Guid AccountId,
    string BillerCode,
    string CustomerReference,
    decimal Amount,
    bool IsAccountBlocked = false,
    bool IsVerified = true);

public record InquireBillRequest(
    Guid AccountId,
    string BillerCode,
    string CustomerReference);

public record SubmitRefundRequest(Guid AccountId, string Reason);
public record ReviewRefundRequest(bool Approved, string? Notes);

public static class PaymentEndpoints
{
    public static IEndpointRouteBuilder MapPaymentProcessingEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/payments/inquiry", async (
            [FromBody] InquireBillRequest request,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(
                new InquireBillQuery(request.AccountId, request.BillerCode, request.CustomerReference),
                ct);

            return Results.Ok(new
            {
                billAmount = result.BillAmount.Amount,
                fee = result.Fee.Amount,
                total = result.Total.Amount
            });
        })
        .WithName("InquireBill");

        app.MapPost("/api/payments", async (
            [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
            [FromBody] CreatePaymentRequest request,
            IMediator mediator,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(idempotencyKey))
                return Results.BadRequest(new { error = "Idempotency-Key header is required." });

            var command = new ProcessPaymentCommand(
                IdempotencyKey: idempotencyKey,
                AccountId: request.AccountId,
                BillerCode: request.BillerCode,
                CustomerReference: request.CustomerReference,
                Amount: request.Amount,
                IsAccountBlocked: request.IsAccountBlocked,
                IsVerified: request.IsVerified);

            var payment = await mediator.Send(command, ct);

            return Results.Ok(new
            {
                payment.Id,
                payment.AccountId,
                payment.BillerCode,
                Amount = payment.Amount.Amount,
                Status = payment.Status.ToString(),
                payment.FailureReason
            });
        })
        .WithName("ProcessPayment");

        app.MapPost("/api/payments/{paymentId:guid}/refund", async (
            Guid paymentId,
            [FromBody] SubmitRefundRequest request,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var refund = await mediator.Send(
                new RequestRefundCommand(paymentId, request.AccountId, request.Reason),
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
        .WithName("RequestRefund");

        app.MapPost("/api/refunds/{refundId:guid}/review", async (
            Guid refundId,
            [FromBody] ReviewRefundRequest request,
            [FromHeader(Name = "X-Actor-Account-Id")] Guid? actorAccountId,
            IMediator mediator,
            CancellationToken ct) =>
        {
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
        .WithName("ReviewRefund");
        return app;
    }
}