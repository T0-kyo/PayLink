using MediatR;
using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Data;
using PayLink.PaymentProcessing.Domain;
using PayLink.Shared.Exceptions;
using PayLink.Contracts.Audit;

namespace PayLink.PaymentProcessing.Application;

public record RequestRefundCommand(
    Guid PaymentId,
    Guid AccountId,
    string Reason) : IRequest<RefundRequest>;

public class RequestRefundHandler(IApplicationDbContext db, IAuditLogger? audit = null)
    : IRequestHandler<RequestRefundCommand, RefundRequest>
{
    public async Task<RefundRequest> Handle(RequestRefundCommand request, CancellationToken ct)
    {
        var payment = await db.Set<Payment>()
            .FirstOrDefaultAsync(p => p.Id == request.PaymentId, ct)
            ?? throw new NotFoundException("Payment not found.");

        if (payment.AccountId != request.AccountId)
            throw new ForbiddenException("You can only request a refund for your own payment.");

        if (payment.Status != PaymentStatus.Completed)
            throw new DomainException($"Only completed payments can be refunded. Current status: {payment.Status}.");

        var alreadyExists = await db.Set<RefundRequest>()
            .AnyAsync(r => r.PaymentId == request.PaymentId, ct);

        if (alreadyExists)
            throw new DomainException("A refund request already exists for this payment.");

        var refund = new RefundRequest(payment.Id, payment.AccountId, payment.Amount, request.Reason);

        await db.Set<RefundRequest>().AddAsync(refund, ct);

        audit?.Record(new AuditRecord(
            AuditActions.RefundRequested,
            AuditEntityTypes.RefundRequest,
            refund.Id,
            refund.Reason,
            refund.AccountId,
            AuditActorKinds.Customer,
            System.Text.Json.JsonSerializer.Serialize(new { amount = refund.Amount.Amount, paymentId = refund.PaymentId })));

        await db.SaveChangesAsync(ct);

        return refund;
    }
}