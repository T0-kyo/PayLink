using System.Text.Json;
using MediatR;
using Microsoft.Extensions.Logging;
using PayLink.Contracts.Audit;
using PayLink.Contracts.Data;
using PayLink.Contracts.Outbox;
using PayLink.Contracts.Fees;
using PayLink.Contracts.Wallet;
using PayLink.FeesCommissions.Application.Ports;
using PayLink.FeesCommissions.Application.Services;
using PayLink.FeesCommissions.Domain.Entities;

namespace PayLink.FeesCommissions.Application.Commands.RecordCommission;

/// <summary>
/// Top-level handler: creates the <see cref="Commission"/> row and credits the agent's wallet through
/// <c>IWalletService</c> (same unit of work), then calls SaveChangesAsync exactly ONCE – so the commission
/// record, the wallet credit and the outbox message are committed together or not at all.
/// </summary>
internal sealed class RecordCommissionHandler(
    ICommissionRepository commissions,
    CommissionCalculator calculator,
    IWalletCreditService walletService,
    IOutboxWriter outbox,
    IApplicationDbContext db,
    TimeProvider clock,
    ILogger<RecordCommissionHandler> logger,
    IAuditLogger? audit = null) : IRequestHandler<RecordCommissionCommand>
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

        var now = clock.GetUtcNow().UtcDateTime;
        var commission = Commission.Record(request.AgentId, request.PaymentId, request.ServiceFee, commissionAmount, now);
        commissions.Add(commission);

        // A promotional (0 fee) payment earns a 0 commission: keep the record, don't write a 0 ledger entry.
        if (commissionAmount.Amount > 0m)
        {
            await walletService.CreditAsync(
                request.AgentWalletId, commissionAmount, $"commission:{request.PaymentId}", CreditType.Commission, ct);

            audit?.Record(new AuditRecord(
                AuditActions.CommissionRecorded,
                AuditEntityTypes.Commission,
                commission.Id,
                "Agent commission credited to wallet.",
                request.AgentId,
                AuditActorKinds.System,
                JsonSerializer.Serialize(new
                {
                    paymentId = request.PaymentId,
                    agentWalletId = request.AgentWalletId,
                    serviceFee = request.ServiceFee.Amount,
                    commissionAmount = commissionAmount.Amount
                })));

            // OUTBOX: announced in the same transaction as the commission row and the wallet credit.
            outbox.Enqueue(new CommissionRecordedEvent(
                request.PaymentId, request.AgentId, request.AgentWalletId, commissionAmount, now));
        }

        await db.SaveChangesAsync(ct);
    }
}
