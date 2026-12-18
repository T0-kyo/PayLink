using MediatR;
using Microsoft.EntityFrameworkCore;
using PayLink.BillerCatalog.Application.Mapping;
using PayLink.BillerCatalog.Domain;
using PayLink.BillerCatalog.Domain.Exceptions;
using PayLink.Contracts.Audit;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Data;
using PayLink.Contracts.Outbox;
using PayLink.Shared.ValueObjects;


namespace PayLink.BillerCatalog.Application.Commands;

public record UpdateBillerCommand(
    Guid Id,
    string Name,
    Money MinAmount,
    Money MaxAmount,
    string RequiredFieldsJson,
    bool SupportsInquiry,
    bool SupportsReconciliation,
    string ApiVersion,
    string? ActorReason = null,
    Guid? ActorAccountId = null) : IRequest<BillerInfo>;

public class UpdateBillerCommandHandler(IApplicationDbContext db, IOutboxWriter outbox, IAuditLogger? audit = null)
    : IRequestHandler<UpdateBillerCommand, BillerInfo>
{
    public async Task<BillerInfo> Handle(UpdateBillerCommand request, CancellationToken ct)
    {
        var biller = await db.Set<Biller>()
            .FirstOrDefaultAsync(b => b.Id == request.Id, ct)
            ?? throw new BillerNotFoundException(request.Id);

        biller.Update(
            request.Name,
            request.MinAmount,
            request.MaxAmount,
            request.RequiredFieldsJson,
            request.SupportsInquiry,
            request.SupportsReconciliation,
            request.ApiVersion);

        audit?.Record(new AuditRecord(
            AuditActions.BillerUpdated,
            AuditEntityTypes.Biller,
            biller.Id,
            request.ActorReason,
            request.ActorAccountId,
            request.ActorAccountId is null ? AuditActorKinds.System : AuditActorKinds.Admin,
            System.Text.Json.JsonSerializer.Serialize(new { code = biller.Code, name = biller.Name })));

        outbox.Enqueue(
            new BillerChangedEvent("Updated", biller.Id, biller.Code, DateTimeOffset.UtcNow));

        await db.SaveChangesAsync(ct);

        return BillerMapper.ToInfo(biller);
    }
}