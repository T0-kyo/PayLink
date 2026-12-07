using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

using Microsoft.AspNetCore.Mvc;
using PayLink.PaymentProcessing.Application;
using PayLink.PaymentProcessing.Domain.Fraud;

namespace PayLink.PaymentProcessing.Endpoints;

public record CreatePaymentRequest(
    Guid AccountId,
    string BillerCode,
    string CustomerReference,
    decimal Amount,
    bool IsAccountBlocked = false,
    bool IsVerified = true,
    int PaymentsInLastMinute = 1,
    decimal SpentToday = 0m);

public static class PaymentEndpoints
{
    public static IEndpointRouteBuilder MapPaymentProcessingEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/payments", async (
            [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
            [FromBody] CreatePaymentRequest request,
            PaymentOrchestrator orchestrator,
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
                FraudContext: new FraudCheckContext(
                    request.IsAccountBlocked,
                    request.IsVerified,
                    request.PaymentsInLastMinute,
                    request.SpentToday,
                    request.Amount));

            var payment = await orchestrator.ProcessAsync(command, ct);

            return Results.Ok(new
            {
                payment.Id,
                payment.AccountId,
                payment.BillerCode,
                payment.Amount,
                Status = payment.Status.ToString(),
                payment.FailureReason
            });
        })
        .WithName("ProcessPayment");

        return app;
    }
}