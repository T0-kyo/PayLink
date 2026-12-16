using MediatR;


namespace PayLink.Contracts.Outbox;

public interface IOutboxWriter
{
    void Enqueue(INotification integrationEvent);
}