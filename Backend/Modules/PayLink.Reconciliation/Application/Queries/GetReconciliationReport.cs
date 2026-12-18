using System.Text.Json.Serialization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Data;
using PayLink.Reconciliation.Domain;

namespace PayLink.Reconciliation.Application.Queries;

public sealed record GetReconciliationReportQuery(string BillerCode, DateOnly BusinessDate)
    : IRequest<ReconciliationReportDto?>;

public sealed record ReconciliationReportDto(
    Guid SettlementFileId,
    string BillerCode,
    DateOnly BusinessDate,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] SettlementFileStatus Status,
    int LineCount,
    int MatchedCount,
    int FinalizedCompletedCount,
    int FinalizedFailedCount,
    int RefundedCount,
    int DiscrepancyCount,
    string? Error,
    DateTime ReceivedAt,
    IReadOnlyList<ReconciliationItemDto> Items);

public sealed record ReconciliationItemDto(
    string Reference,
    Guid? PaymentId,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] ReconciliationItemKind Kind,
    bool IsDiscrepancy,
    string Detail,
    decimal? Amount);

/// <summary>Read side (CQRS): AsNoTracking, projected straight to DTOs, no domain entities returned.</summary>
internal sealed class GetReconciliationReportQueryHandler(IApplicationDbContext db)
    : IRequestHandler<GetReconciliationReportQuery, ReconciliationReportDto?>
{
    public async Task<ReconciliationReportDto?> Handle(GetReconciliationReportQuery request, CancellationToken ct)
    {
        var billerCode = (request.BillerCode ?? string.Empty).Trim().ToUpperInvariant();

        var file = await db.Set<SettlementFile>()
            .AsNoTracking()
            .Where(f => f.BillerCode == billerCode && f.BusinessDate == request.BusinessDate)
            .OrderByDescending(f => f.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (file is null)
            return null;

        var items = await db.Set<ReconciliationItem>()
            .AsNoTracking()
            .Where(i => i.SettlementFileId == file.Id)
            .OrderBy(i => i.CreatedAt)
            .Select(i => new ReconciliationItemDto(
                i.Reference,
                i.PaymentId,
                i.Kind,
                i.IsDiscrepancy,
                i.Detail,
                i.Amount == null ? null : i.Amount.Amount))
            .ToListAsync(ct);

        return new ReconciliationReportDto(
            file.Id,
            file.BillerCode,
            file.BusinessDate,
            file.Status,
            file.LineCount,
            items.Count(i => i.Kind == ReconciliationItemKind.Matched),
            items.Count(i => i.Kind == ReconciliationItemKind.FinalizedCompleted),
            items.Count(i => i.Kind == ReconciliationItemKind.FinalizedFailed),
            items.Count(i => i.Kind == ReconciliationItemKind.RefundedNotInSettlement),
            items.Count(i => i.IsDiscrepancy),
            file.ErrorMessage,
            file.ReceivedAt,
            items);
    }
}
