using MediatR;
using Microsoft.Extensions.Logging;
using PayLink.Contracts.Data;
using PayLink.Contracts.Wallet;
using PayLink.FeesCommissions.Application.Ports;
using PayLink.FeesCommissions.Application.Services;
using PayLink.FeesCommissions.Domain.Entities;

namespace PayLink.FeesCommissions.Application.Commands.RecordCommission;

/// <summary>
/// Top-level handler: creates the <see cref="Commission"/> row and credits the agent's wallet through
/// <c>IWalletService</c> (same unit of work), then calls SaveChangesAsync exactly ONCE – so the commission
/// record and the wallet credit are committed together or not at all.
/// </summary>
internal sealed class RecordCommissionHandler(
    ICommissionRepository commissions,
    CommissionCalculator calculator,
    IWalletService walletService,
    IApplicationDbContext db,
    TimeProvider clock,
    ILogger<RecordCommissionHandler> logger) : IRequestHandler<RecordCommissionCommand>
{
    public async Task Handle(RecordCommissionCommand request, CancellationToken ct)
    {
        // Events are delivered at-least-once (Outbox). A second delivery must be a harmless no-op.
        if (await commissions.ExistsForPaymentAsync(request.PaymentId, ct))
        {
            logger.LogInformation("Commission for payment {PaymentId} already recorded - ignoring duplicate.", request.PaymentId);
            return;
        }

        var commissionAmount = calculator.Calculate(request.ServiceFee);

        commissions.Add(Commission.Record(
            request.AgentId, request.PaymentId, request.ServiceFee, commissionAmount, clock.GetUtcNow().UtcDateTime));

        // A promotional (0 fee) payment earns a 0 commission: keep the record, don't write a 0 ledger entry.
        if (commissionAmount.Amount > 0m)
        {
            await walletService.CreditAsync(
                request.AgentWalletId, commissionAmount, $"commission:{request.PaymentId}", CreditType.Commission, ct);
        }

        await db.SaveChangesAsync(ct);
    }
}
