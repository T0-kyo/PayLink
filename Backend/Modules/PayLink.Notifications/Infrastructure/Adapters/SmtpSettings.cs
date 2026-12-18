namespace PayLink.Notifications.Infrastructure.Adapters;

/// <summary>
/// Bound from the "Smtp" section of appsettings.json, and from the environment as Smtp__Host,
/// Smtp__Port, Smtp__User, Smtp__Password, Smtp__FromAddress, Smtp__FromName and Smtp__UseStartTls.
///
/// Nothing here is provider specific: any relay that speaks SMTP submission works (Mailtrap, Ethereal,
/// Brevo, a Workspace relay, a self-hosted Postfix). Credentials come from .env only and are never
/// committed to the repository.
/// </summary>
public class SmtpSettings
{
    public const string SectionName = "Smtp";

    /// <summary>Submission host, for example smtp-relay.brevo.com or sandbox.smtp.mailtrap.io.</summary>
    public string? Host { get; set; }

    /// <summary>587 for STARTTLS, 465 for implicit TLS.</summary>
    public int Port { get; set; } = 587;

    /// <summary>True = STARTTLS on 587. False = implicit TLS on 465.</summary>
    public bool UseStartTls { get; set; } = true;

    public string? User { get; set; }
    public string? Password { get; set; }

    /// <summary>Optional. Falls back to <see cref="User"/> when empty.</summary>
    public string? FromAddress { get; set; }

    public string FromName { get; set; } = "PayLink";

    /// <summary>Complete enough to try a real send: a host and credentials are both required.</summary>
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Host) &&
        !string.IsNullOrWhiteSpace(User) &&
        !string.IsNullOrWhiteSpace(Password);

    public string SenderAddress =>
        string.IsNullOrWhiteSpace(FromAddress) ? User ?? string.Empty : FromAddress;
}
