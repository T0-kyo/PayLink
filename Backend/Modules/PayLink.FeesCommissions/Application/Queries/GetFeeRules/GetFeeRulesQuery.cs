using MediatR;
using PayLink.FeesCommissions.Application.DTOs;

namespace PayLink.FeesCommissions.Application.Queries.GetFeeRules;

public sealed record GetFeeRulesQuery(Guid? BillerId, bool IncludeInactive) : IRequest<IReadOnlyList<FeeRuleDto>>;
