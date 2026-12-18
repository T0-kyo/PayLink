using MediatR;
using Microsoft.EntityFrameworkCore;
using PayLink.BillerCatalog.Application.Mapping;
using PayLink.BillerCatalog.Domain;
using PayLink.BillerCatalog.Domain.Exceptions;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Data;
using PayLink.Contracts.Outbox;


namespace PayLink.BillerCatalog.Application.Commands;

public record ActivateBillerCommand(Guid Id) : IRequest<BillerInfo>;

public class ActivateBillerCommandHandler(IApplicationDbContext db, IOutboxWriter outbox)
    : IRequestHandler<ActivateBillerCommand, BillerInfo>
{
    public async Task<BillerInfo> Handle(ActivateBillerCommand request, CancellationToken ct)
    {
        var biller = await db.Set<Biller>()
            .FirstOrDefaultAsync(b => b.Id == request.Id, ct)
            ?? throw new BillerNotFoundException(request.Id);

        biller.Activate();

        outbox.Enqueue(
            new BillerChangedEvent("Activated", biller.Id, biller.Code, DateTimeOffset.UtcNow));

        await db.SaveChangesAsync(ct);

        return BillerMapper.ToInfo(biller);
    }
}