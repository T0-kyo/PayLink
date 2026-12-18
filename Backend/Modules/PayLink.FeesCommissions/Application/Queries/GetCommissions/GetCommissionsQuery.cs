using MediatR;
using PayLink.FeesCommissions.Application.DTOs;

namespace PayLink.FeesCommissions.Application.Queries.GetCommissions;

public sealed record GetCommissionsQuery(Guid? AgentId, DateTime? From, DateTime? To, int? Page, int? PageSize)
    : IRequest<PagedResult<CommissionDto>>;
