using PayLink.Notifications.Application;
using PayLink.Notifications.Domain;

namespace PayLink.Tests.Notifications;

public class NotificationMessageBuilderTests
{
    [Fact]
    public void Completed_ShouldMentionAmountAndBiller()
    {
        var json = new NotificationPayload("ELECTRO_CO", 350m, 2.5m, null).ToJson();

        var message = NotificationMessageBuilder.Build(NotificationTrigger.PaymentCompleted, json);

        Assert.Contains("350", message.Body);
        Assert.Contains("ELECTRO_CO", message.Body);
        Assert.Contains("successful", message.Body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Failed_ShouldMentionReasonAndRefund()
    {
        var json = new NotificationPayload("AQUA_CO", 200m, null, "Invalid meter").ToJson();

        var message = NotificationMessageBuilder.Build(NotificationTrigger.PaymentFailed, json);

        Assert.Contains("Invalid meter", message.Body);
        Assert.Contains("returned", message.Body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Unknown_ShouldSayStillProcessing()
    {
        var json = new NotificationPayload("TOPUP_NET", 50m, null, null).ToJson();

        var message = NotificationMessageBuilder.Build(NotificationTrigger.PaymentUnknown, json);

        Assert.Contains("processed", message.Body, StringComparison.OrdinalIgnoreCase);
    }
}
