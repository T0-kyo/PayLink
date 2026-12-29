using MediatR;
using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Data;
using PayLink.PaymentProcessing.Domain;
using PayLink.Shared.Exceptions;

namespace PayLink.PaymentProcessing.Application;

public record PaymentRefundSummary(
    Guid Id,
    decimal Amount,
    string Reason,
    string Status,
    string? ReviewerNotes,
    DateTime CreatedAt,
    DateTime? ReviewedAt);

public record PaymentHistoryResult(
    Guid Id,
    Guid AccountId,
    string BillerCode,
    string CustomerReference,
    string? BillerReference,
    decimal Amount,
    decimal Fee,
    decimal Total,
    string Status,
    string? FailureReason,
    int RetryCount,
    DateTime? NextRetryAt,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    IReadOnlyList<PaymentRefundSummary> Refunds,
    string AuditHistoryUrl);

/// <summary>FR-20: support lookup of a payment by PayLink payment ID or external biller reference.</summary>
public record GetPaymentByReferenceQuery(string Reference) : IRequest<PaymentHistoryResult>;

public class GetPaymentByReferenceHandler(IApplicationDbContext db)
    : IRequestHandler<GetPaymentByReferenceQuery, PaymentHistoryResult>
{
    public async Task<PaymentHistoryResult> Handle(GetPaymentByReferenceQuery request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Reference))
            throw new DomainException("Payment reference is required.");

        var reference = request.Reference.Trim();
        Payment? payment = null;

        if (Guid.TryParse(reference, out var paymentId))
        {
            payment = await db.Set<Payment>()
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == paymentId, ct);
        }

        payment ??= await db.Set<Payment>()
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.BillerReference == reference, ct);

        if (payment is null)
            throw new NotFoundException($"Payment '{reference}' was not found.");

        var refunds = await db.Set<RefundRequest>()
            .AsNoTracking()
            .Where(r => r.PaymentId == payment.Id)
            .OrderBy(r => r.CreatedAt)
            .Select(r => new PaymentRefundSummary(
                r.Id,
                r.Amount.Amount,
                r.Reason,
                r.Status.ToString(),
                r.ReviewerNotes,
                r.CreatedAt,
                r.ReviewedAt))
            .ToListAsync(ct);

        return new PaymentHistoryResult(
            payment.Id,
            payment.AccountId,
            payment.BillerCode,
            payment.CustomerReference,
            payment.BillerReference,
            payment.Amount.Amount,
            payment.Fee.Amount,
            payment.Amount.Amount + payment.Fee.Amount,
            payment.Status.ToString(),
            payment.FailureReason,
            payment.RetryCount,
            payment.NextRetryAt,
            payment.CreatedAt,
            payment.UpdatedAt,
            refunds,
            $"/api/audit?entityType=Payment&entityId={payment.Id}");
    }
}
