using MediatR;
using PayLink.Contracts.Data;
using PayLink.Contracts.Fees;
using PayLink.Contracts.Outbox;
using PayLink.FeesCommissions.Application.DTOs;
using PayLink.FeesCommissions.Application.Ports;
using PayLink.FeesCommissions.Domain.Entities;
using PayLink.FeesCommissions.Domain.Enums;
using PayLink.Shared.Exceptions;

namespace PayLink.FeesCommissions.Application.Commands.CreateFeeRule;

internal sealed class CreateFeeRuleHandler(
    IFeeRuleRepository rules,
    IOutboxWriter outbox,
    IApplicationDbContext db,
    TimeProvider clock) : IRequestHandler<CreateFeeRuleCommand, Guid>
{
    public async Task<Guid> Handle(CreateFeeRuleCommand request, CancellationToken ct)
    {
        if (await rules.ActiveRuleExistsAsync(request.BillerId, request.ServiceId, null, ct))
            throw new ConflictException(
                "An active fee rule already exists for this biller/service. Update or deactivate it instead.");

        if (!string.IsNullOrWhiteSpace(request.BillerCode)
            && await rules.ActiveRuleExistsByBillerCodeAsync(request.BillerCode, request.ServiceId, null, ct))
        {
            throw new ConflictException(
                $"An active fee rule already exists for biller code '{request.BillerCode.Trim().ToUpperInvariant()}'.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var rule = FeeRule.Create(
            request.BillerId, request.ServiceId, request.Rule.ToParameters(), now, request.BillerCode);

        // Decision #8: only one biller may have a 0-EGP promotion during any overlapping interval.
        if (rule.FeeType == FeeType.Promotional
            && await rules.OverlappingPromotionExistsAsync(rule.PromotionStart!.Value, rule.PromotionEnd!.Value, null, ct))
        {
            throw new ConflictException("Another active promotional rule overlaps the requested promotion window.");
        }

        rules.Add(rule);
        outbox.Enqueue(new FeeRuleCreatedEvent(
            rule.Id, rule.BillerId, rule.ServiceId, rule.BillerCode, rule.FeeType.ToString(), now));

        await db.SaveChangesAsync(ct);
        return rule.Id;
    }
}
