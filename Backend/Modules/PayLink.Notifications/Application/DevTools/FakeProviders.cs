using MediatR;
using PayLink.Notifications.Application.Ports;

namespace PayLink.Notifications.Application.DevTools;

public sealed record FakeProviderStatus(bool SmsShouldFail, bool EmailShouldFail, bool PushShouldFail);

public sealed record GetFakeProvidersQuery : IRequest<FakeProviderStatus>;

/// <summary>Null means "leave unchanged".</summary>
public sealed record SetFakeProvidersCommand(bool? SmsShouldFail, bool? EmailShouldFail, bool? PushShouldFail)
    : IRequest<FakeProviderStatus>;

internal sealed class GetFakeProvidersQueryHandler(IFakeProviderControl control)
    : IRequestHandler<GetFakeProvidersQuery, FakeProviderStatus>
{
    public Task<FakeProviderStatus> Handle(GetFakeProvidersQuery request, CancellationToken ct) =>
        Task.FromResult(FakeProviderStatusFactory.From(control));
}

internal sealed class SetFakeProvidersCommandHandler(IFakeProviderControl control)
    : IRequestHandler<SetFakeProvidersCommand, FakeProviderStatus>
{
    public Task<FakeProviderStatus> Handle(SetFakeProvidersCommand request, CancellationToken ct)
    {
        if (request.SmsShouldFail is { } sms) control.SmsShouldFail = sms;
        if (request.EmailShouldFail is { } email) control.EmailShouldFail = email;
        if (request.PushShouldFail is { } push) control.PushShouldFail = push;

        return Task.FromResult(FakeProviderStatusFactory.From(control));
    }

}

internal static class FakeProviderStatusFactory
{
    public static FakeProviderStatus From(IFakeProviderControl control) =>
        new(control.SmsShouldFail, control.EmailShouldFail, control.PushShouldFail);
}
