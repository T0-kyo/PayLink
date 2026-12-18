using MediatR;

namespace PayLink.UnitTests.Support;

public sealed class SenderSpy : ISender
{
    public List<object> Sent { get; } = new();

    public static (ISender Sender, SenderSpy Spy) Create()
    {
        var spy = new SenderSpy();
        return (spy, spy);
    }

    public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
    {
        Sent.Add(request);
        return Task.FromResult(default(TResponse)!);
    }

    public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
        where TRequest : IRequest
    {
        Sent.Add(request!);
        return Task.CompletedTask;
    }

    public Task<object?> Send(object request, CancellationToken cancellationToken = default)
    {
        Sent.Add(request);
        return Task.FromResult<object?>(null);
    }

    public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
        IStreamRequest<TResponse> request, CancellationToken cancellationToken = default)
        => EmptyStream<TResponse>();

    public IAsyncEnumerable<object?> CreateStream(
        object request, CancellationToken cancellationToken = default)
        => EmptyStream<object?>();

    private static async IAsyncEnumerable<T> EmptyStream<T>()
    {
        await Task.CompletedTask;
        yield break;
    }
}
