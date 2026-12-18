using MediatR;
using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Data;
using PayLink.PaymentProcessing.Domain;
using PayLink.PaymentProcessing.Domain.Fraud;
using PayLink.Shared.Exceptions;

namespace PayLink.PaymentProcessing.Application;

public class ProcessPaymentHandler(
    PaymentOrchestrator orchestrator,
    IApplicationDbContext db,
    IAccountLookupService accountLookup,
    IBillerCatalogService billerCatalog)
    : IRequestHandler<ProcessPaymentCommand, ProcessPaymentResult>
{
    public async Task<ProcessPaymentResult> Handle(ProcessPaymentCommand request, CancellationToken ct)
    {
        var account = await accountLookup.GetByIdAsync(request.AccountId, ct)
            ?? throw new NotFoundException($"Account {request.AccountId} was not found.");
            
        await billerCatalog.EnsurePaymentAllowedAsync(
            request.BillerCode,
            request.Amount,
            request.CustomerReference,
            ct);

        var now = DateTime.UtcNow;
        var oneMinuteAgo = now.AddMinutes(-1);
        var startOfToday = now.Date;

        var paymentsInLastMinute = await db.Set<Payment>()
            .CountAsync(p => p.AccountId == request.AccountId && p.CreatedAt >= oneMinuteAgo, ct);

        var todaysAmounts = await db.Set<Payment>()
            .Where(p => p.AccountId == request.AccountId
                     && p.CreatedAt >= startOfToday
                     && p.Status != PaymentStatus.Rejected
                     && p.Status != PaymentStatus.Failed
                     && p.Status != PaymentStatus.Refunded)
            .Select(p => p.Amount)
            .ToListAsync(ct);

        var spentToday = todaysAmounts.Sum(m => m.Amount);

        // Account status and verification level are derived strictly from the server, never from client flags.
        var fraudContext = new FraudCheckContext(
            account.IsBlocked,
            account.IsVerified,
            paymentsInLastMinute,
            spentToday,
            request.Amount.Amount);

        var payment = await orchestrator.ProcessAsync(request, fraudContext, ct);
        return ProcessPaymentResult.FromPayment(payment);
    }
}