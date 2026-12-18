namespace PayLink.Notifications.Application.Ports;

/// <summary>Port: sends one SMS. Throws if the provider is unavailable.</summary>
internal interface ISmsSender
{
    Task SendAsync(string phoneNumber, string message, CancellationToken ct = default);
}

/// <summary>Port: sends one email. Throws if the provider is unavailable.</summary>
internal interface IEmailSender
{
    Task SendAsync(string emailAddress, string subject, string body, CancellationToken ct = default);
}

/// <summary>Port: sends one push notification. Throws if the provider is unavailable.</summary>
internal interface IPushSender
{
    Task SendAsync(string deviceToken, string title, string body, CancellationToken ct = default);
}

/// <summary>Runtime switch used by the fake providers to simulate outages (hard case 5).</summary>
internal interface IFakeProviderControl
{
    bool SmsShouldFail { get; set; }
    bool EmailShouldFail { get; set; }
    bool PushShouldFail { get; set; }
}
