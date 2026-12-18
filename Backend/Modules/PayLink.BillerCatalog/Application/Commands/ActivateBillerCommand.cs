using MediatR;
using Microsoft.EntityFrameworkCore;
using PayLink.BillerCatalog.Application.Mapping;
using PayLink.BillerCatalog.Domain;
using PayLink.BillerCatalog.Domain.Exceptions;
using PayLink.Contracts.Audit;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Data;
using PayLink.Contracts.Outbox;


namespace PayLink.BillerCatalog.Application.Commands;

public record ActivateBillerCommand(Guid Id, string? ActorReason = null, Guid? ActorAccountId = null)
    : IRequest<BillerInfo>;

public class ActivateBillerCommandHandler(IApplicationDbContext db, IOutboxWriter outbox, IAuditLogger? audit = null)
    : IRequestHandler<ActivateBillerCommand, BillerInfo>
{
    public async Task<BillerInfo> Handle(ActivateBillerCommand request, CancellationToken ct)
    {
        var biller = await db.Set<Biller>()
            .FirstOrDefaultAsync(b => b.Id == request.Id, ct)
            ?? throw new BillerNotFoundException(request.Id);

        biller.Activate();

        audit?.Record(new AuditRecord(
            AuditActions.BillerActivated,
            AuditEntityTypes.Biller,
            biller.Id,
            request.ActorReason,
            request.ActorAccountId,
            request.ActorAccountId is null ? AuditActorKinds.System : AuditActorKinds.Admin,
            System.Text.Json.JsonSerializer.Serialize(new { code = biller.Code })));

        outbox.Enqueue(
            new BillerChangedEvent("Activated", biller.Id, biller.Code, DateTimeOffset.UtcNow));

        await db.SaveChangesAsync(ct);

        return BillerMapper.ToInfo(biller);
    }
}