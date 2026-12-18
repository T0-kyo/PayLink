using MediatR;
using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Data;
using PayLink.Contracts.Outbox;
using PayLink.Contracts.Payments;
using PayLink.PaymentProcessing.Domain;
using PayLink.Shared.Exceptions;


namespace PayLink.PaymentProcessing.Application;

public record ReviewRefundCommand(
    Guid RefundRequestId,
    bool Approved,
    string? Notes) : IRequest<RefundRequest>;

public class ReviewRefundHandler(
    IApplicationDbContext db,
    IOutboxWriter outbox)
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
        }

        await db.SaveChangesAsync(ct);
        return refund;
    }
}