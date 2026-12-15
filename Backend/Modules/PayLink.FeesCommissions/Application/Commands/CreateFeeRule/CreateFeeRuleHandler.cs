using MediatR;
using PayLink.Contracts.Data;
using PayLink.FeesCommissions.Application.DTOs;
using PayLink.FeesCommissions.Application.Ports;
using PayLink.FeesCommissions.Domain.Entities;
using PayLink.Shared.Exceptions;

namespace PayLink.FeesCommissions.Application.Commands.CreateFeeRule;

internal sealed class CreateFeeRuleHandler(IFeeRuleRepository rules, IApplicationDbContext db, TimeProvider clock)
    : IRequestHandler<CreateFeeRuleCommand, Guid>
{
    public async Task<Guid> Handle(CreateFeeRuleCommand request, CancellationToken ct)
    {
        if (await rules.ActiveRuleExistsAsync(request.BillerId, request.ServiceId, null, ct))
            throw new ConflictException(
                "An active fee rule already exists for this biller/service. Update or deactivate it instead.");

        var rule = FeeRule.Create(
            request.BillerId, request.ServiceId, request.Rule.ToParameters(), clock.GetUtcNow().UtcDateTime);

        rules.Add(rule);
        await db.SaveChangesAsync(ct);
        return rule.Id;
    }
}
