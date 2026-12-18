using PayLink.Shared.Entities;

namespace PayLink.Notifications.Domain;

/// <summary>
/// One outgoing message (one channel) about one payment event.
/// Delivery problems only ever change THIS entity - never the payment.
/// </summary>
public class Notification : BaseEntity
{
    public const int MaxErrorLength = 2000;

    public Guid AccountId { get; private set; }
    public Guid? PaymentId { get; private set; }
    public NotificationChannel Channel { get; private set; }
    public NotificationTrigger Trigger { get; private set; }
    public string TemplateCode { get; private set; } = string.Empty;
    public string Payload { get; private set; } = string.Empty;
    public NotificationStatus Status { get; private set; }

    /// <summary>Number of FAILED delivery attempts so far.</summary>
    public int RetryCount { get; private set; }

    public string? LastError { get; private set; }
    public DateTime? NextAttemptAt { get; private set; }
    public DateTime? SentAt { get; private set; }

    private Notification() { } // EF Core

    public static Notification Create(
        Guid accountId,
        Guid? paymentId,
        NotificationChannel channel,
        NotificationTrigger trigger,
        string payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
            throw new ArgumentException("Payload is required.", nameof(payload));

        return new Notification
        {
            AccountId = accountId,
            PaymentId = paymentId,
            Channel = channel,
            Trigger = trigger,
            TemplateCode = $"{trigger}.{channel}",
            Payload = payload,
            Status = NotificationStatus.Pending
        };
    }

    public void MarkSent(DateTime utcNow)
    {
        EnsurePending(nameof(MarkSent));
        Status = NotificationStatus.Sent;
        SentAt = utcNow;
        NextAttemptAt = null;
        MarkAsUpdated();
    }

    /// <summary>
    /// Records a failed attempt. Allows up to <paramref name="maxRetries"/> RETRIES after the first
    /// failure (brief 2.6 / FR-23: "retried 3 times"), then gives up and marks the notification Undelivered.
    /// </summary>
    public void RegisterFailure(string error, int maxRetries, TimeSpan retryDelay, DateTime utcNow)
    {
        EnsurePending(nameof(RegisterFailure));

        RetryCount++;
        LastError = Truncate(error);

        if (RetryCount > maxRetries)
        {
            Status = NotificationStatus.Undelivered;
            NextAttemptAt = null;
        }
        else
        {
            NextAttemptAt = utcNow + retryDelay;
        }

        MarkAsUpdated();
    }

    /// <summary>Gives up immediately (retrying cannot help, e.g. no phone number on file).</summary>
    public void MarkUndelivered(string reason)
    {
        EnsurePending(nameof(MarkUndelivered));
        Status = NotificationStatus.Undelivered;
        LastError = Truncate(reason);
        NextAttemptAt = null;
        MarkAsUpdated();
    }

    private void EnsurePending(string action)
    {
        if (Status != NotificationStatus.Pending)
            throw new InvalidOperationException($"Cannot execute '{action}' while notification is '{Status}'.");
    }

    private static string Truncate(string value) =>
        value.Length <= MaxErrorLength ? value : value[..MaxErrorLength];
}
