using MediatR;
using PayLink.Notifications.Application.Ports;

namespace PayLink.Notifications.Application.DevTools;

public sealed record FakeProviderStatus(bool SmsShouldFail, bool PushShouldFail);

public sealed record GetFakeProvidersQuery : IRequest<FakeProviderStatus>;

/// <summary>Null means "leave unchanged".</summary>
public sealed record SetFakeProvidersCommand(bool? SmsShouldFail, bool? PushShouldFail) : IRequest<FakeProviderStatus>;

internal sealed class GetFakeProvidersQueryHandler(IFakeProviderControl control)
    : IRequestHandler<GetFakeProvidersQuery, FakeProviderStatus>
{
    public Task<FakeProviderStatus> Handle(GetFakeProvidersQuery request, CancellationToken ct) =>
        Task.FromResult(new FakeProviderStatus(control.SmsShouldFail, control.PushShouldFail));
}

internal sealed class SetFakeProvidersCommandHandler(IFakeProviderControl control)
    : IRequestHandler<SetFakeProvidersCommand, FakeProviderStatus>
{
    public Task<FakeProviderStatus> Handle(SetFakeProvidersCommand request, CancellationToken ct)
    {
        if (request.SmsShouldFail is { } sms) control.SmsShouldFail = sms;
        if (request.PushShouldFail is { } push) control.PushShouldFail = push;

        return Task.FromResult(new FakeProviderStatus(control.SmsShouldFail, control.PushShouldFail));
    }
}
