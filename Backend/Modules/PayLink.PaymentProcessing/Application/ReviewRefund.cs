using MediatR;
using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Data;
using PayLink.Contracts.Outbox;
using PayLink.Contracts.Payments;
using PayLink.PaymentProcessing.Domain;
using PayLink.Shared.Exceptions;
using PayLink.Contracts.Audit;


namespace PayLink.PaymentProcessing.Application;

public record ReviewRefundCommand(
    Guid RefundRequestId,
    bool Approved,
    string? Notes,
    Guid? ActorAccountId = null) : IRequest<RefundRequest>;

public class ReviewRefundHandler(
    IApplicationDbContext db,
    IOutboxWriter outbox,
    IAuditLogger? audit = null)
    : IRequestHandler<ReviewRefundCommand, RefundRequest>
{
    public async Task<RefundRequest> Handle(ReviewRefundCommand request, CancellationToken ct)
    {
        var refund = await db.Set<RefundRequest>()
            .FirstOrDefaultAsync(r => r.Id == request.RefundRequestId, ct)
            ?? throw new NotFoundException("Refund request not found.");

        if (request.Approved)
        {
            refund.Approve(request.Notes);

            var payment = await db.Set<Payment>()
                .FirstOrDefaultAsync(p => p.Id == refund.PaymentId, ct)
                ?? throw new NotFoundException("Associated payment not found.");

            payment.MarkRefunded();

            Record(AuditActions.RefundApproved, refund, request,
                new { amount = refund.Amount.Amount, paymentId = refund.PaymentId });

            outbox.Enqueue(
                new RefundApprovedEvent(
                    refund.Id,
                    refund.PaymentId,
                    refund.AccountId,
                    refund.Amount.Amount,
                    DateTimeOffset.UtcNow));
        }
        else
        {
            refund.Reject(request.Notes ?? "Rejected by support.");

            Record(AuditActions.RefundRejected, refund, request,
                new { amount = refund.Amount.Amount, paymentId = refund.PaymentId });
        }

        await db.SaveChangesAsync(ct);
        return refund;
    }

    /// <summary>FR-25: a support decision and the money it moves are audited together.</summary>
    private void Record(string action, RefundRequest refund, ReviewRefundCommand request, object details) =>
        audit?.Record(new AuditRecord(
            action,
            AuditEntityTypes.RefundRequest,
            refund.Id,
            request.Notes,
            request.ActorAccountId,
            request.ActorAccountId is null ? AuditActorKinds.System : AuditActorKinds.Support,
            System.Text.Json.JsonSerializer.Serialize(details)));
}