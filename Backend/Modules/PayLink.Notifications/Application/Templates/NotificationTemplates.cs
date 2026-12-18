using PayLink.Notifications.Domain;

namespace PayLink.Notifications.Application.Templates;

/// <summary>Bound from the "NotificationTemplates" section of appsettings.json (Options pattern).</summary>
public class NotificationTemplates
{
    public const string SectionName = "NotificationTemplates";

    public NotificationTemplate PaymentCompleted { get; set; } = new()
    {
        Title = "Payment successful",
        Body = "Your payment of {Amount} to {BillerCode} was successful.[[ Service fee: {Fee}.]]"
    };

    public NotificationTemplate PaymentFailed { get; set; } = new()
    {
        Title = "Payment failed",
        Body = "Your payment of {Amount} to {BillerCode} failed[[ ({Reason})]]. The held funds were returned to your wallet."
    };

    public NotificationTemplate PaymentUnknown { get; set; } = new()
    {
        Title = "Payment is being processed",
        Body = "Your payment of {Amount} to {BillerCode} is still being processed. Your funds are on hold and we will notify you once it is confirmed."
    };

    public NotificationTemplate For(NotificationTrigger trigger) => trigger switch
    {
        NotificationTrigger.PaymentCompleted => PaymentCompleted,
        NotificationTrigger.PaymentFailed => PaymentFailed,
        NotificationTrigger.PaymentUnknown => PaymentUnknown,
        _ => throw new ArgumentOutOfRangeException(nameof(trigger), trigger, "No template for this trigger.")
    };
}

public class NotificationTemplate
{
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
}
