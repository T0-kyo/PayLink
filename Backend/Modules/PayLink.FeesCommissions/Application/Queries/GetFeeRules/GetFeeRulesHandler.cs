using MediatR;
using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Data;
using PayLink.FeesCommissions.Application.DTOs;
using PayLink.FeesCommissions.Domain.Entities;

namespace PayLink.FeesCommissions.Application.Queries.GetFeeRules;

internal sealed class GetFeeRulesHandler(IApplicationDbContext db)
    : IRequestHandler<GetFeeRulesQuery, IReadOnlyList<FeeRuleDto>>
{
    public async Task<IReadOnlyList<FeeRuleDto>> Handle(GetFeeRulesQuery request, CancellationToken ct)
    {
        var query = db.Set<FeeRule>().AsNoTracking();

        if (request.BillerId is { } billerId)
            query = query.Where(r => r.BillerId == billerId);

        if (!request.IncludeInactive)
            query = query.Where(r => r.IsActive);

        var rows = await query
            .OrderBy(r => r.BillerId)
            .ThenBy(r => r.CreatedAt)
            .Select(r => new
            {
                r.Id,
                r.BillerId,
                r.BillerCode,
                r.ServiceId,
                r.FeeType,
                r.BaseFeeType,
                r.FixedAmount,
                r.Percentage,
                r.MinimumFee,
                r.TierThreshold,
                r.TierBelowFee,
                r.TierAboveFee,
                r.PromotionStart,
                r.PromotionEnd,
                r.IsActive
            })
            .ToListAsync(ct);

        // Money (value-converted column) → plain decimal for the API, done after materialisation.
        return rows.Select(r => new FeeRuleDto(
                r.Id, r.BillerId, r.ServiceId, r.FeeType, r.BaseFeeType,
                r.FixedAmount?.Amount, r.Percentage, r.MinimumFee?.Amount,
                r.TierThreshold?.Amount, r.TierBelowFee?.Amount, r.TierAboveFee?.Amount,
                r.PromotionStart, r.PromotionEnd, r.IsActive, r.BillerCode))
            .ToList();
    }
}
