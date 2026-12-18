using PayLink.Notifications.Application;
using PayLink.Notifications.Application.Templates;
using PayLink.Notifications.Domain;

namespace PayLink.Tests.Notifications;

public class NotificationTemplateTests
{
    private static readonly NotificationTemplates Templates = new();

    private static string Render(NotificationTrigger trigger, NotificationPayload payload) =>
        NotificationMessageBuilder.Build(trigger, payload.ToJson(), Templates).Body;

    [Fact]
    public void Completed_ShouldMentionAmountBillerAndFee()
    {
        var body = Render(NotificationTrigger.PaymentCompleted, new NotificationPayload("ELECTRO", 350m, 2.5m, null));

        Assert.Contains("350.00 EGP", body);
        Assert.Contains("ELECTRO", body);
        Assert.Contains("successful", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Service fee: 2.50 EGP", body);
    }

    [Fact]
    public void Completed_WithoutFee_ShouldDropTheOptionalFeeSentence()
    {
        var body = Render(NotificationTrigger.PaymentCompleted, new NotificationPayload("ELECTRO", 350m, null, null));

        Assert.DoesNotContain("Service fee", body);
        Assert.Contains("successful", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Failed_ShouldCarryTheReasonAndTheRefund()
    {
        var body = Render(NotificationTrigger.PaymentFailed, new NotificationPayload("AQUA", 200m, null, "Invalid meter"));

        Assert.Contains("Invalid meter", body);
        Assert.Contains("returned", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Failed_WithoutReason_ShouldStillReadWell()
    {
        var body = Render(NotificationTrigger.PaymentFailed, new NotificationPayload("AQUA", 200m, null, null));

        Assert.DoesNotContain("()", body);
        Assert.Contains("failed", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Unknown_ShouldSayStillProcessing()
    {
        var body = Render(NotificationTrigger.PaymentUnknown, new NotificationPayload("TOPUP", 50m, null, null));

        Assert.Contains("processed", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Templates_ComeFromConfiguration_NotFromCode()
    {
        var custom = new NotificationTemplates
        {
            PaymentCompleted = new NotificationTemplate { Title = "Done", Body = "Paid {Amount}" }
        };

        var message = NotificationMessageBuilder.Build(
            NotificationTrigger.PaymentCompleted,
            new NotificationPayload("ELECTRO", 10m, null, null).ToJson(),
            custom);

        Assert.Equal("Done", message.Title);
        Assert.Equal("Paid 10.00 EGP", message.Body);
    }
}
