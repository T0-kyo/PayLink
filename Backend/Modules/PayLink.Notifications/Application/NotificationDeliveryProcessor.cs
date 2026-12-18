using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Data;
using PayLink.Notifications.Application.Ports;
using PayLink.Notifications.Application.Templates;
using PayLink.Notifications.Domain;

namespace PayLink.Notifications.Application;

/// <summary>
/// Processes ONE batch of due notifications: send, then record success or failure on the notification row.
/// Kept separate from the BackgroundService so it can be unit-tested without timers.
/// Each notification is saved right after its attempt so a crash cannot make us forget a successful send.
/// </summary>
internal sealed class NotificationDeliveryProcessor(
    IApplicationDbContext db,
    ISmsSender sms,
    IEmailSender email,
    IPushSender push,
    IAccountContactService contacts,
    IOptions<NotificationSettings> options,
    IOptions<NotificationTemplates> templates,
    TimeProvider clock,
    ILogger<NotificationDeliveryProcessor> logger)
{
    private readonly NotificationSettings _settings = options.Value;
    private readonly NotificationTemplates _templates = templates.Value;

    public async Task<int> ProcessDueAsync(CancellationToken ct = default)
    {
        var now = Now();

        var due = await db.Set<Notification>()
            .Where(n => n.Status == NotificationStatus.Pending &&
                        (n.NextAttemptAt == null || n.NextAttemptAt <= now))
            .OrderBy(n => n.CreatedAt)
            .Take(_settings.BatchSize)
            .ToListAsync(ct);

        var contactCache = new Dictionary<Guid, AccountContact?>();

        foreach (var notification in due)
        {
            await DeliverAsync(notification, contactCache, ct);
            await db.SaveChangesAsync(ct);
        }

        return due.Count;
    }

    private async Task DeliverAsync(
        Notification notification,
        Dictionary<Guid, AccountContact?> contactCache,
        CancellationToken ct)
    {
        try
        {
            if (!contactCache.TryGetValue(notification.AccountId, out var contact))
            {
                contact = await contacts.GetContactAsync(notification.AccountId, ct);
                contactCache[notification.AccountId] = contact;
            }

            var message = NotificationMessageBuilder.Build(notification.Trigger, notification.Payload, _templates);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(_settings.SendTimeoutSeconds));

            switch (notification.Channel)
            {
                case NotificationChannel.Sms:
                    var phone = contact?.PhoneNumber;
                    if (string.IsNullOrWhiteSpace(phone))
                    {
                        notification.MarkUndelivered("No phone number on file.");
                        LogUndelivered(notification);
                        return;
                    }
                    await sms.SendAsync(phone, message.Body, timeout.Token);
                    break;

                case NotificationChannel.Email:
                    var address = contact?.EmailAddress;
                    if (string.IsNullOrWhiteSpace(address))
                    {
                        notification.MarkUndelivered("No email address on file.");
                        LogUndelivered(notification);
                        return;
                    }
                    await email.SendAsync(address, message.Title, message.Body, timeout.Token);
                    break;

                case NotificationChannel.Push:
                    var token = contact?.DeviceToken;
                    if (string.IsNullOrWhiteSpace(token))
                    {
                        notification.MarkUndelivered("No device token on file.");
                        LogUndelivered(notification);
                        return;
                    }
                    await push.SendAsync(token, message.Title, message.Body, timeout.Token);
                    break;

                default:
                    throw new NotSupportedException($"Unsupported channel '{notification.Channel}'.");
            }

            notification.MarkSent(Now());
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw; // host is shutting down - leave the notification Pending
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex,
                "Delivery failed for notification {NotificationId} ({Channel}) on attempt {Attempt}",
                notification.Id, notification.Channel, notification.RetryCount + 1);

            notification.RegisterFailure(
                ex.Message,
                _settings.MaxRetries,
                TimeSpan.FromSeconds(_settings.RetryDelaySeconds),
                Now());

            if (notification.Status == NotificationStatus.Undelivered)
                LogUndelivered(notification);
        }
    }

    private void LogUndelivered(Notification n) =>
        logger.LogError(
            "Notification {NotificationId} ({Channel}) for payment {PaymentId} marked Undelivered: {Error}",
            n.Id, n.Channel, n.PaymentId, n.LastError);

    private DateTime Now() => clock.GetUtcNow().UtcDateTime;
}
