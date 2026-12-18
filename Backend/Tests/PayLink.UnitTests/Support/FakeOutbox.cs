using MediatR;
using PayLink.Contracts.Outbox;

namespace PayLink.UnitTests.Support;

/// <summary>Captures what a handler put in the outbox (the real writer adds OutboxMessage rows to the unit of work).</summary>
public sealed class FakeOutbox : IOutboxWriter
{
    public List<object> Events { get; } = new();

    public void Enqueue(INotification integrationEvent) => Events.Add(integrationEvent);

    public IEnumerable<T> Of<T>() => Events.OfType<T>();
}
