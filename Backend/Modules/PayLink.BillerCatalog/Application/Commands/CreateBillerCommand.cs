using MediatR;
using Microsoft.EntityFrameworkCore;
using PayLink.BillerCatalog.Application.Mapping;
using PayLink.BillerCatalog.Domain;
using PayLink.Contracts.Audit;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Data;
using PayLink.Contracts.Outbox;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;


namespace PayLink.BillerCatalog.Application.Commands;

public record CreateBillerCommand(
    string Code,
    string Name,
    Money MinAmount,
    Money MaxAmount,
    string RequiredFieldsJson,
    bool SupportsInquiry,
    bool SupportsReconciliation,
    string ApiVersion = "v1",
    string? ActorReason = null,
    Guid? ActorAccountId = null) : IRequest<BillerInfo>;

public class CreateBillerCommandHandler(IApplicationDbContext db, IOutboxWriter outbox, IAuditLogger? audit = null)
    : IRequestHandler<CreateBillerCommand, BillerInfo>
{
    public async Task<BillerInfo> Handle(CreateBillerCommand request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Code))
            throw new DomainException("Biller code is required.");

        var normalizedCode = request.Code.Trim().ToUpperInvariant();

        var alreadyExists = await db.Set<Biller>()
            .AnyAsync(b => b.Code == normalizedCode, ct);

        if (alreadyExists)
            throw new DomainException($"Biller code '{normalizedCode}' already exists.");

        var biller = new Biller(
            normalizedCode,
            request.Name,
            request.MinAmount,
            request.MaxAmount,
            request.RequiredFieldsJson,
            request.SupportsInquiry,
            request.SupportsReconciliation,
            request.ApiVersion);

        db.Set<Biller>().Add(biller);

        audit?.Record(new AuditRecord(
            AuditActions.BillerCreated,
            AuditEntityTypes.Biller,
            biller.Id,
            request.ActorReason,
            request.ActorAccountId,
            request.ActorAccountId is null ? AuditActorKinds.System : AuditActorKinds.Admin,
            System.Text.Json.JsonSerializer.Serialize(new { code = biller.Code, name = biller.Name })));

        outbox.Enqueue(
            new BillerChangedEvent("Created", biller.Id, biller.Code, DateTimeOffset.UtcNow));

        await db.SaveChangesAsync(ct);

        return BillerMapper.ToInfo(biller);
    }
}