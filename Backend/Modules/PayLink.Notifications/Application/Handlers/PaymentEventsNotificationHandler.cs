using MediatR;
using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Data;
using PayLink.Contracts.Payments;
using PayLink.Notifications.Domain;

namespace PayLink.Notifications.Application.Handlers;

/// <summary>
/// Observer: reacts to payment events delivered by the Host's Outbox worker.
/// It ONLY creates Pending notification rows (one per channel) and saves - it never sends anything.
/// Sending happens later in <see cref="NotificationDeliveryProcessor"/>, so a slow or dead SMS provider
/// can never delay, fail or roll back a payment.
/// </summary>
internal sealed class PaymentEventsNotificationHandler(IApplicationDbContext db) :
    INotificationHandler<PaymentCompletedEvent>,
    INotificationHandler<PaymentFailedEvent>,
    INotificationHandler<PaymentUnknownEvent>
{
    public Task Handle(PaymentCompletedEvent e, CancellationToken ct) =>
        EnqueueAsync(e.AccountId, e.PaymentId, NotificationTrigger.PaymentCompleted,
            new NotificationPayload(e.BillerCode, e.Amount, e.Fee, null), ct);

    public Task Handle(PaymentFailedEvent e, CancellationToken ct) =>
        EnqueueAsync(e.AccountId, e.PaymentId, NotificationTrigger.PaymentFailed,
            new NotificationPayload(e.BillerCode, e.Amount, null, e.Reason), ct);

    public Task Handle(PaymentUnknownEvent e, CancellationToken ct) =>
        EnqueueAsync(e.AccountId, e.PaymentId, NotificationTrigger.PaymentUnknown,
            new NotificationPayload(e.BillerCode, e.Amount, null, null), ct);

    private async Task EnqueueAsync(
        Guid accountId,
        Guid paymentId,
        NotificationTrigger trigger,
        NotificationPayload payload,
        CancellationToken ct)
    {
        // The Outbox is at-least-once, so the same event can arrive twice. Never create duplicates.
        var existingChannels = await db.Set<Notification>()
            .Where(n => n.PaymentId == paymentId && n.Trigger == trigger)
            .Select(n => n.Channel)
            .ToListAsync(ct);

        var json = payload.ToJson();
        var added = false;

        foreach (var channel in Enum.GetValues<NotificationChannel>())
        {
            if (existingChannels.Contains(channel))
                continue;

            db.Set<Notification>().Add(Notification.Create(accountId, paymentId, channel, trigger, json));
            added = true;
        }

        if (added)
            await db.SaveChangesAsync(ct);
    }
}
