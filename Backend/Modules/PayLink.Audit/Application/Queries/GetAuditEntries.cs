using System.Text.Json.Serialization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PayLink.Audit.Domain;
using PayLink.Contracts.Data;

namespace PayLink.Audit.Application.Queries;

/// <summary>Support / auditor view. Every filter is optional except the page size.</summary>
public sealed record GetAuditEntriesQuery(
    string? Action,
    string? EntityType,
    Guid? EntityId,
    Guid? ActorAccountId,
    DateTime? FromUtc,
    DateTime? ToUtc,
    int? Limit) : IRequest<IReadOnlyList<AuditEntryDto>>;

public sealed record AuditEntryDto(
    Guid Id,
    string Action,
    string EntityType,
    Guid? EntityId,
    Guid? ActorAccountId,
    string ActorKind,
    string? Reason,
    string? Details,
    DateTime OccurredAt);

/// <summary>Read side (CQRS): AsNoTracking, projected straight to DTOs, newest first.</summary>
internal sealed class GetAuditEntriesQueryHandler(IApplicationDbContext db)
    : IRequestHandler<GetAuditEntriesQuery, IReadOnlyList<AuditEntryDto>>
{
    private const int DefaultLimit = 100;
    private const int MaxLimit = 500;

    public async Task<IReadOnlyList<AuditEntryDto>> Handle(GetAuditEntriesQuery request, CancellationToken ct)
    {
        IQueryable<AuditEntry> query = db.Set<AuditEntry>().AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Action))
        {
            var action = request.Action.Trim();
            query = query.Where(a => a.Action == action);
        }

        if (!string.IsNullOrWhiteSpace(request.EntityType))
        {
            var entityType = request.EntityType.Trim();
            query = query.Where(a => a.EntityType == entityType);
        }

        if (request.EntityId is { } entityId)
            query = query.Where(a => a.EntityId == entityId);

        if (request.ActorAccountId is { } actorAccountId)
            query = query.Where(a => a.ActorAccountId == actorAccountId);

        if (request.FromUtc is { } from)
            query = query.Where(a => a.OccurredAt >= from);

        if (request.ToUtc is { } to)
            query = query.Where(a => a.OccurredAt <= to);

        var limit = Math.Clamp(request.Limit ?? DefaultLimit, 1, MaxLimit);

        return await query
            .OrderByDescending(a => a.OccurredAt)
            .Take(limit)
            .Select(a => new AuditEntryDto(
                a.Id, a.Action, a.EntityType, a.EntityId, a.ActorAccountId, a.ActorKind,
                a.Reason, a.Details, a.OccurredAt))
            .ToListAsync(ct);
    }
}
