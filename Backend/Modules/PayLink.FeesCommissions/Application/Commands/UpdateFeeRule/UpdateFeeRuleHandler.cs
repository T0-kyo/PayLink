using MediatR;
using PayLink.Contracts.Data;
using PayLink.FeesCommissions.Application.DTOs;
using PayLink.FeesCommissions.Application.Ports;
using PayLink.FeesCommissions.Domain.Exceptions;
using PayLink.Shared.Exceptions;

namespace PayLink.FeesCommissions.Application.Commands.UpdateFeeRule;

internal sealed class UpdateFeeRuleHandler(IFeeRuleRepository rules, IApplicationDbContext db, TimeProvider clock)
    : IRequestHandler<UpdateFeeRuleCommand>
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

        rule.Update(request.Rule.ToParameters(), now);

        if (request.IsActive) rule.Activate(now);
        else rule.Deactivate(now);

        await db.SaveChangesAsync(ct);
    }
}
