using MediatR;
using System.Text.Json;
using PayLink.Contracts.Data;
using PayLink.Contracts.Outbox;


namespace PayLink.Host.Persistence;

public class OutboxWriter : IOutboxWriter
{
    private readonly IApplicationDbContext _db;

    public OutboxWriter(IApplicationDbContext db)
    {
        _db = db;
    }

    public void Enqueue(INotification integrationEvent)
    {
        var eventType = integrationEvent.GetType();

        var message = new OutboxMessage
        {
            Id = Guid.CreateVersion7(),
            Type = eventType.AssemblyQualifiedName ?? eventType.FullName ?? eventType.Name,
            Content = JsonSerializer.Serialize(integrationEvent, eventType),
            OccurredOn = DateTime.UtcNow,
            RetryCount = 0
        };

        _db.Set<OutboxMessage>().Add(message);
    }
}