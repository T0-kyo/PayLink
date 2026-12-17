using System.Text.Json;
using PayLink.Notifications.Domain;
using PayLink.Shared.ValueObjects;

namespace PayLink.Notifications.Application;

/// <summary>What we store (as JSON) in NOTIFICATIONS.payload.</summary>
internal sealed record NotificationPayload(string BillerCode, decimal Amount, decimal? Fee, string? Reason)
{
    public string ToJson() => JsonSerializer.Serialize(this);

    public static NotificationPayload FromJson(string json) =>
        JsonSerializer.Deserialize<NotificationPayload>(json)
        ?? throw new InvalidOperationException("Notification payload is empty.");
}

internal readonly record struct NotificationMessage(string Title, string Body);

internal static class NotificationMessageBuilder
{
    public static NotificationMessage Build(NotificationTrigger trigger, string payloadJson)
    {
        var p = NotificationPayload.FromJson(payloadJson);
        var amount = new Money(p.Amount);

        return trigger switch
        {
            NotificationTrigger.PaymentCompleted => new NotificationMessage(
                "Payment successful",
                $"Your payment of {amount} to {p.BillerCode} was successful." +
                (p.Fee is { } fee ? $" Service fee: {new Money(fee)}." : string.Empty)),

            NotificationTrigger.PaymentFailed => new NotificationMessage(
                "Payment failed",
                $"Your payment of {amount} to {p.BillerCode} failed" +
                (string.IsNullOrWhiteSpace(p.Reason) ? "." : $" ({p.Reason}).") +
                " The held funds were returned to your wallet."),

            NotificationTrigger.PaymentUnknown => new NotificationMessage(
                "Payment is being processed",
                $"Your payment of {amount} to {p.BillerCode} is still being processed. " +
                "Your funds are on hold and we will notify you once it is confirmed."),

            _ => throw new ArgumentOutOfRangeException(nameof(trigger), trigger, "Unsupported trigger.")
        };
    }
}
