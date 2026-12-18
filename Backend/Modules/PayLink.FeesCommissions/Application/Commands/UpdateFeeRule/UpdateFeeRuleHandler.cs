using System.Text.Json;
using MediatR;
using PayLink.Contracts.Audit;
using PayLink.Contracts.Data;
using PayLink.Contracts.Fees;
using PayLink.Contracts.Outbox;
using PayLink.Contracts.Security;
using PayLink.FeesCommissions.Application.DTOs;
using PayLink.FeesCommissions.Application.Ports;
using PayLink.FeesCommissions.Domain.Enums;
using PayLink.FeesCommissions.Domain.Exceptions;
using PayLink.Shared.Exceptions;

namespace PayLink.FeesCommissions.Application.Commands.UpdateFeeRule;

internal sealed class UpdateFeeRuleHandler(
    IFeeRuleRepository rules,
    IOutboxWriter outbox,
    IApplicationDbContext db,
    TimeProvider clock,
    IAuditLogger? audit = null,
    ICurrentUser? currentUser = null) : IRequestHandler<UpdateFeeRuleCommand>
{
    public async Task Handle(UpdateFeeRuleCommand request, CancellationToken ct)
    {
        var rule = await rules.GetByIdAsync(request.FeeRuleId, ct)
                   ?? throw new FeeRuleNotFoundException(request.FeeRuleId);

        var now = clock.GetUtcNow().UtcDateTime;

        if (request.IsActive && !rule.IsActive
            && await rules.ActiveRuleExistsAsync(rule.BillerId, rule.ServiceId, rule.Id, ct))
        {
            throw new ConflictException("Another active fee rule already exists for this biller/service.");
        }

        var effectiveCode = request.BillerCode is not null ? request.BillerCode : rule.BillerCode;
        if (request.IsActive && !string.IsNullOrWhiteSpace(effectiveCode)
            && await rules.ActiveRuleExistsByBillerCodeAsync(effectiveCode, rule.ServiceId, rule.Id, ct))
        {
            throw new ConflictException(
                $"Another active fee rule already exists for biller code '{effectiveCode.Trim().ToUpperInvariant()}'.");
        }

        var parameters = request.Rule.ToParameters();

        // Validate promotion overlap before mutating if the resulting rule will be active.
        if (request.IsActive && parameters.FeeType == FeeType.Promotional
            && parameters.PromotionStart is { } start && parameters.PromotionEnd is { } end
            && end > start
            && await rules.OverlappingPromotionExistsAsync(start, end, rule.Id, ct))
        {
            throw new ConflictException("Another active promotional rule overlaps the requested promotion window.");
        }

        rule.Update(parameters, now, request.BillerCode);

        if (request.IsActive) rule.Activate(now);
        else rule.Deactivate(now);

        audit?.Record(new AuditRecord(
            AuditActions.FeeRuleUpdated,
            AuditEntityTypes.FeeRule,
            rule.Id,
            "Fee rule updated.",
            currentUser?.AccountId,
            currentUser?.Role ?? AuditActorKinds.Admin,
            JsonSerializer.Serialize(new { rule.BillerId, rule.ServiceId, rule.BillerCode, feeType = rule.FeeType.ToString(), rule.IsActive })));
        outbox.Enqueue(new FeeRuleUpdatedEvent(
            rule.Id, rule.BillerId, rule.ServiceId, rule.BillerCode, rule.FeeType.ToString(), rule.IsActive, now));

        await db.SaveChangesAsync(ct);
    }
}
