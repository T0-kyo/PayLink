using Microsoft.Extensions.Options;
using PayLink.Notifications.Application.Ports;

namespace PayLink.Notifications.Infrastructure.Adapters;

internal sealed class FakeProviderControl : IFakeProviderControl
{
    private volatile bool _smsShouldFail;
    private volatile bool _emailShouldFail;
    private volatile bool _pushShouldFail;

    public FakeProviderControl(IOptions<FakeProviderSettings> options)
    {
        _smsShouldFail = options.Value.SmsShouldFail;
        _emailShouldFail = options.Value.EmailShouldFail;
        _pushShouldFail = options.Value.PushShouldFail;
    }

    public bool SmsShouldFail
    {
        get => _smsShouldFail;
        set => _smsShouldFail = value;
    }

    public bool EmailShouldFail
    {
        get => _emailShouldFail;
        set => _emailShouldFail = value;
    }

    public bool PushShouldFail
    {
        get => _pushShouldFail;
        set => _pushShouldFail = value;
    }
}
