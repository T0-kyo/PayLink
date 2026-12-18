using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Data;
using PayLink.FeesCommissions.Application.DTOs;
using PayLink.FeesCommissions.Application.Services;
using PayLink.FeesCommissions.Application.Settings;
using PayLink.FeesCommissions.Domain.Entities;
using PayLink.Shared.Exceptions;

namespace PayLink.FeesCommissions.Application.Queries.GetCommissions;

internal sealed class GetCommissionsHandler(
    IApplicationDbContext db, IOptions<FeesCommissionsSettings> options, CommissionAccessPolicy access)
    : IRequestHandler<GetCommissionsQuery, PagedResult<CommissionDto>>
{
    public async Task<PagedResult<CommissionDto>> Handle(GetCommissionsQuery request, CancellationToken ct)
    {
        if (request.From is { } f && request.To is { } t && f > t)
            throw new DomainException("'From' date cannot be after 'To' date.");

        // AUTHORIZATION: an agent only ever sees their OWN commissions; staff may filter by any agent.
        var agentFilter = access.ResolveAgentFilter(request.AgentId);

        var settings = options.Value;
        var page = Math.Max(request.Page ?? 1, 1);
        var pageSize = Math.Clamp(request.PageSize ?? settings.DefaultPageSize, 1, settings.MaxPageSize);

        var query = db.Set<Commission>().AsNoTracking();

        if (agentFilter is { } agentId) query = query.Where(c => c.AgentId == agentId);
        if (request.From is { } from) query = query.Where(c => c.CreatedAt >= from);
        if (request.To is { } to) query = query.Where(c => c.CreatedAt <= to);

        var total = await query.CountAsync(ct);

        var rows = await query
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new { c.Id, c.AgentId, c.PaymentId, c.ServiceFee, c.CommissionAmount, c.CreatedAt })
            .ToListAsync(ct);

        var items = rows
            .Select(c => new CommissionDto(c.Id, c.AgentId, c.PaymentId, c.ServiceFee.Amount, c.CommissionAmount.Amount, c.CreatedAt))
            .ToList();

        return new PagedResult<CommissionDto>(items, page, pageSize, total);
    }
}
